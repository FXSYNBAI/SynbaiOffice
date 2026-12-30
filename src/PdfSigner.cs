using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace Synbai.Office;

/// <summary>
/// Semnare PAdES-B cu actualizare incrementală: adaugă un câmp de semnătură
/// în formular (plus o interfață vizibilă pe ultima pagină), calculează
/// /ByteRange, construiește CMS detacat peste digestul porțiilor din fișier
/// și atașează totul la final — fără rescrierea documentului. Secțiunea xref
/// nouă conține doar obiectele schimbate/noi; restul se găsesc prin /Prev.
/// </summary>
public sealed class PdfSigner
{
    private readonly byte[] _data;
    private readonly PdfParser _parser;
    private readonly X509Certificate2 _cert;
    private readonly RSA _rsa;
    private readonly DateTimeOffset _signingTime;

    public PdfSigner(byte[] data, X509Certificate2 cert)
    {
        _data = data;
        _cert = cert;
        _rsa = cert.GetRSAPrivateKey()
            ?? throw new InvalidOperationException("The certificate does not have an RSA private key.");
        if (_rsa.KeySize <= 0)
            throw new InvalidOperationException(
                "The private key for certificate '" + cert.Subject[..Math.Min(40, cert.Subject.Length)]
                + "…' is not locally accessible (for example, the key is held by a cloud provider)."
                + " Choose a certificate with a local private key.");
        _signingTime = DateTimeOffset.UtcNow;
        _parser = PdfParser.Parse(data);
    }

    /// <summary>Semnează documentul și întoarce noul conținut PDF.</summary>
    public byte[] Sign(string name, string? reason)
    {
        if (_parser.IsEncrypted)
            throw new PdfParseException("Password-protected PDFs cannot be signed in the app yet.");

        var chain = _parser.PageChain();
        if (chain.Count == 0)
            throw new PdfParseException("The PDF does not contain any pages.");

        // ── 1. Planificarea obiectelor ──
        int baseNum = Math.Max(_parser.MaxObjectNumber + 1, 1);
        int fieldNum = baseNum;
        int widgetNum = baseNum + 1;
        int sigNum = baseNum + 2;
        int? newFormNum = _parser.AcroFormRef is null ? baseNum + 3 : null;

        // Generațiile noi pentru obiectele rescrise (catalog, arborele paginilor, formular).
        var oldFormRef = _parser.AcroFormRef; // poate să lipsească → formul nou
        var newGen = new Dictionary<int, int>
        {
            [_parser.RootRef.Number] = _parser.RootRef.Generation + 1,
        };
        foreach (var node in chain)
            newGen[node.Number] = node.Generation + 1;
        if (oldFormRef is { } oldForm)
            newGen[oldForm.Number] = oldForm.Generation + 1;

        string R(int num, int gen) => $"{num} {gen} R";
        var objects = new List<(int Num, int Gen, string Text)>();

        // ── 2. Rescrierea catalogului ──
        var catalog = Clone(_parser.Catalog);
        catalog.Set("Pages", R(chain[0].Number, newGen[chain[0].Number]));
        if (newFormNum is { } newForm)
            catalog.Set("AcroForm", R(newForm, 0));
        else if (oldFormRef is { } existingForm)
            catalog.Set("AcroForm", R(existingForm.Number, newGen[existingForm.Number]));
        else
            throw new PdfParseException("Could not locate the PDF signature form.");
        objects.Add((_parser.RootRef.Number,
                      newGen[_parser.RootRef.Number],
                      SerializeObject(_parser.RootRef.Number, newGen[_parser.RootRef.Number], catalog)));

        // ── 3. Rescrierea arborelelor de pagini + adăugarea interfeței pe ultima pagină ──
        for (int i = 0; i < chain.Count; i++)
        {
            var node = chain[i];
            var dict = Clone(_parser.GetDictionary(node.Number)
                ?? throw new PdfParseException($"Could not read page tree node {node.Number}."));
            bool isTree = dict.GetName("Type") == "Pages";

            if (isTree && i + 1 < chain.Count)
            {
                var next = chain[i + 1];
                var kids = dict.GetRaw("Kids");
                if (kids is not null)
                    dict.Set("Kids", ReplaceRefInArray(kids, next, R(next.Number, newGen[next.Number])));
            }
            if (dict.Contains("Parent"))
            {
                var parent = i > 0 ? chain[i - 1] : _parser.RootRef;
                dict.Set("Parent", R(parent.Number, newGen[parent.Number]));
            }
            if (i == chain.Count - 1)
            {
                var ann = dict.GetRaw("Annots");
                string widgetRef = R(widgetNum, 0);
                dict.Set("Annots", ann is null ? $"[{widgetRef}]" : AppendToArray(ann, widgetRef));
            }
            objects.Add((node.Number, newGen[node.Number],
                SerializeObject(node.Number, newGen[node.Number], dict)));
        }

        // ── 4. Formularul de semnături ──
        PdfDict formDict;
        if (newFormNum is { } formNum)
        {
            formDict = Clone(_parser.DirectAcroForm ?? new PdfDict());
            formDict.Set("Fields", AppendField(formDict.GetRaw("Fields"), R(fieldNum, 0)));
            formDict.Set("SigFlags", "3");
            objects.Add((formNum, 0, SerializeObject(formNum, 0, formDict)));
        }
        else
        {
            var existing = oldFormRef!.Value;
            formDict = Clone(_parser.GetDictionary(existing.Number)
                ?? throw new PdfParseException("Could not read the PDF signature form."));
            formDict.Set("Fields", AppendField(formDict.GetRaw("Fields"), R(fieldNum, 0)));
            formDict.Set("SigFlags", "3");
            objects.Add((existing.Number, newGen[existing.Number],
                SerializeObject(existing.Number, newGen[existing.Number], formDict)));
        }

        // A signature field and its cryptographic signature dictionary are
        // separate PDF objects. The field owns the widget and points to the
        // signature value through /V.
        var signatureField = new PdfDict();
        signatureField.Set("FT", "/Sig");
        signatureField.Set("T", Utf16Hex($"SynbaiOfficeSignature{sigNum}"));
        signatureField.Set("V", R(sigNum, 0));
        signatureField.Set("Kids", $"[{R(widgetNum, 0)}]");
        objects.Add((fieldNum, 0, SerializeObject(fieldNum, 0, signatureField)));

        // ── 5. Interfața vizibilă (widget) pe ultima pagină ──
        var lastPage = chain[^1];
        var widget = new PdfDict();
        widget.Set("Type", "/Annot");
        widget.Set("Subtype", "/Widget");
        widget.Set("P", R(lastPage.Number, newGen[lastPage.Number]));
        widget.Set("Parent", R(fieldNum, 0));
        widget.Set("Rect", ComputeWidgetRect(_parser.GetDictionary(lastPage.Number)));
        if (!string.IsNullOrWhiteSpace(reason))
            widget.Set("Contents", Utf16Hex(reason));
        objects.Add((widgetNum, 0, SerializeObject(widgetNum, 0, widget)));

        // ── 6. Dicționarul de semnătură + CMS (iterativ până la stabilitate) ──
        // Conform PAdES, /ByteRange acoperă întregul fișier, cu excepția valorii
        // /Contents. Deoarece xref/trailer/startxref sunt adăugate după obiectul
        // de semnătură, construim în fiecare iterație un draft complet al fișierului
        // și calculăm digestul direct din el; lungimea CMS fiind fixă pentru un
        // certificat dat, bucla converge în 2–3 pași.
        var nameHex = Utf16Hex(name);
        string mDate = _signingTime.ToUniversalTime().ToString("yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture);
        string byterangeText = "0 0 0 0";
        int contentsLen = 0;
        byte[] cms = Array.Empty<byte>();
        long objectsBeforeSig = objects.Sum(o => Encoding.Latin1.GetByteCount(o.Text));
        long sigObjStart = _data.Length + objectsBeforeSig;
        long lastFileEnd = 0;

        for (int it = 0; it < 12; it++)
        {
            var sigDict = BuildSigDict(nameHex, mDate, byterangeText, new byte[contentsLen], reason);
            string objText = SerializeObject(sigNum, 0, sigDict);
            var draftObjects = new List<(int Num, int Gen, string Text)>(objects) { (sigNum, 0, objText) };
            byte[] draft = Assemble(draftObjects);

            int contentsPos = objText.IndexOf("<", objText.IndexOf("/Contents", StringComparison.Ordinal), StringComparison.Ordinal);
            long contentsValueStart = sigObjStart + contentsPos;
            long contentsValueEnd = contentsValueStart + 1 + 2 * contentsLen + 1;
            long fileEnd = draft.Length;

            long len1 = contentsValueStart;
            long len2 = fileEnd - contentsValueEnd;
            string newBR = $"[0 {len1} {contentsValueEnd} {len2}]";

            var digestInput = new byte[len1 + len2];
            Buffer.BlockCopy(draft, 0, digestInput, 0, (int)len1);
            Buffer.BlockCopy(draft, (int)contentsValueEnd, digestInput, (int)len1, (int)len2);
            // messageDigest = SHA-256 peste porțiile din /ByteRange (convenția PAdES);
            // PdfCms.Build așteaptă hash-ul deja calculat, nu biții raw.
            cms = PdfCms.Build(SHA256.HashData(digestInput), _cert, _rsa, _signingTime);

            bool stable = newBR == byterangeText && cms.Length == contentsLen;
            byterangeText = newBR;
            contentsLen = cms.Length;
            lastFileEnd = fileEnd;
            if (stable) break;
        }
        if (contentsLen == 0 || cms.Length != contentsLen)
            throw new PdfParseException("Could not build a stable CMS signature (the size did not converge).");

        var finalSigDict = BuildSigDict(nameHex, mDate, byterangeText, cms, reason);
        objects.Add((sigNum, 0, SerializeObject(sigNum, 0, finalSigDict)));
        byte[] result = Assemble(objects);
        if (result.Length != lastFileEnd)
            throw new PdfParseException("The final file layout does not match the signed byte range.");
        return result;
    }

    // ── Helper-e de serializare ──

    /// <summary>Copie mutabilă a unui dicționar (intrări identice ca text brut).</summary>
    private static PdfDict Clone(PdfDict source)
    {
        var clone = new PdfDict();
        foreach (var entry in source.Entries)
            clone.Set(entry.Key, entry.Value);
        return clone;
    }

    /// <summary>„N G obj … endobj” din conținutul dicționarului (Latin1: octeți identici).</summary>
    private static string SerializeObject(int number, int generation, PdfDict dict)
        => $"{number} {generation} obj\n{dict}\nendobj\n";

    /// <summary>Dicționarul de semnătură PAdES (filtre, dată, conținut CMS hex, byte range).</summary>
    private static PdfDict BuildSigDict(string nameHex, string mDate, string byterangeText, byte[] cms, string? reason)
    {
        var dict = new PdfDict();
        dict.Set("Type", "/Sig");
        dict.Set("Filter", "/Adobe.PPKLite");
        dict.Set("SubFilter", "/adbe.pkcs7.detached");
        dict.Set("M", $"(D:{mDate})");
        dict.Set("Contents", HexString(cms));
        dict.Set("ByteRange", byterangeText);
        dict.Set("Name", nameHex); // numele semnatarului, UTF-16BE hex
        if (!string.IsNullOrWhiteSpace(reason)) dict.Set("Reason", Utf16Hex(reason));
        return dict;
    }

    /// <summary>Șir hex PDF între „&lt;…&gt;”: UTF-16BE cu BOM (FEFF), hex majuscule, fără separatoare.</summary>
    private static string Utf16Hex(string text)
    {
        var bytes = new byte[2 + text.Length * 2];
        bytes[0] = 0xFE; bytes[1] = 0xFF;
        for (int i = 0; i < text.Length; i++)
        {
            ushort u = text[i];
            bytes[2 + i * 2] = (byte)(u >> 8);
            bytes[3 + i * 2] = (byte)u;
        }
        return HexString(bytes);
    }

    private static string HexString(byte[] bytes) => "<" + Convert.ToHexString(bytes) + ">";

    /// <summary>Rect al interfeței de semnătură, dedus din /MediaBox (pagină A4 implicit).</summary>
    private static string ComputeWidgetRect(PdfDict? page)
    {
        double[] box = [0, 0, 595, 842]; // A4
        var raw = page?.GetRaw("MediaBox");
        if (raw is not null)
        {
            var nums = Regex.Matches(raw, @"-?\d+(?:\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
            if (nums.Length >= 4) box = nums.Take(4).ToArray();
        }
        double width = Math.Max(1, box[2] - box[0]);
        double w = Math.Min(220, width * 0.4);
        double h = Math.Min(48, (box[3] - box[1]) * 0.06);
        double x = box[0] + width - w - 24;
        double y = box[1] + 24;
        return $"{x:F2} {y:F2} {x + w:F2} {y + h:F2}";
    }

    /// <summary>Înlocuiește o referință indirectă într-un array PDF („12 0 R” → alt text).</summary>
    private static string ReplaceRefInArray(string raw, PdfRef target, string replacement)
    {
        var pattern = $@"(?<!\d){target.Number}\s+{target.Generation}\s+[Rr](?!\d)";
        return Regex.Replace(raw, pattern, replacement);
    }

    /// <summary>Adaugă o referință la sfârșitul unui array PDF (crează array dacă lipsește).</summary>
    private static string AppendToArray(string raw, string element)
    {
        var t = raw.Trim();
        if (t.StartsWith('[') && t.EndsWith(']'))
            return t[..^1] + " " + element + "]";
        return $"[{t} {element}]";
    }

    private string AppendField(string? rawFields, string fieldReference)
    {
        if (string.IsNullOrWhiteSpace(rawFields)) return $"[{fieldReference}]";
        var value = PdfValue.FromRaw(rawFields);
        if (value.Type == PdfValue.Kind.Ref)
            rawFields = _parser.GetRawObject(value.Ref)
                ?? throw new PdfParseException("Could not read the AcroForm fields array.");
        if (!rawFields.TrimStart().StartsWith("[", StringComparison.Ordinal))
            throw new PdfParseException("AcroForm /Fields is not a valid PDF array.");
        return AppendToArray(rawFields, fieldReference);
    }

    // ── Asamblarea fișierului final ──

    /// <summary>
    /// Actualizare incrementală: datele vechi + obiectele rescrise/noi + secțiune xref
    /// clasică nouă (doar obiectele schimbate) + trailer cu /Prev + startxref + %%EOF.
    /// </summary>
    private byte[] Assemble(List<(int Num, int Gen, string Text)> objects)
    {
        long dataLen = _data.Length;
        var objectBytes = objects.Select(o => Encoding.Latin1.GetBytes(o.Text)).ToArray();

        // Offsete reale în fișier, în ordinea alipirii obiectelor.
        var entries = new List<(int Num, int Gen, long Offset)>();
        long offset = dataLen;
        for (int i = 0; i < objects.Count; i++)
        {
            entries.Add((objects[i].Num, objects[i].Gen, offset));
            offset += objectBytes[i].Length;
        }
        entries.Sort((a, b) => a.Num.CompareTo(b.Num));

        // Secțiunea xref clasică: subsecțiuni de numere consecutive, intrări de 20 octeți.
        var xref = new StringBuilder("xref\n");
        int i2 = 0;
        while (i2 < entries.Count)
        {
            int j = i2;
            while (j + 1 < entries.Count && entries[j + 1].Num == entries[j].Num + 1) j++;
            xref.Append($"{entries[i2].Num} {j - i2 + 1}\n");
            for (int k = i2; k <= j; k++)
                xref.Append($"{entries[k].Offset:D10} {entries[k].Gen:D5} n \n");
            i2 = j + 1;
        }
        string xrefText = xref.ToString();
        long xrefStart = offset;
        offset += Encoding.Latin1.GetByteCount(xrefText);

        var root = _parser.RootRef;
        int size = Math.Max(_parser.MaxObjectNumber, objects.Max(o => o.Num)) + 1;
        string trailer = $"trailer\n<< /Size {size} /Root {root.Number} {root.Generation + 1} R /Prev {_parser.OldStartxrefOffset} >>\n";
        offset += Encoding.Latin1.GetByteCount(trailer);
        string tail = $"startxref\n{xrefStart}\n%%EOF\n";
        offset += Encoding.Latin1.GetByteCount(tail);

        var result = new byte[offset];
        Buffer.BlockCopy(_data, 0, result, 0, (int)dataLen);
        int pos = (int)dataLen;
        foreach (var b in objectBytes)
        {
            Buffer.BlockCopy(b, 0, result, pos, b.Length);
            pos += b.Length;
        }
        pos = WriteText(result, pos, xrefText);
        pos = WriteText(result, pos, trailer);
        WriteText(result, pos, tail);
        return result;

        static int WriteText(byte[] buffer, int pos, string text)
        {
            byte[] bytes = Encoding.Latin1.GetBytes(text);
            Buffer.BlockCopy(bytes, 0, buffer, pos, bytes.Length);
            return pos + bytes.Length;
        }
    }
}
