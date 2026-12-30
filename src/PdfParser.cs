using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Synbai.Office;

/// <summary>Erori specifice PDF-ului (mesajele sunt destinate utilizatorului).</summary>
public sealed class PdfParseException(string message) : Exception(message);

/// <summary>Referință indirectă PDF: „N G R”.</summary>
public readonly struct PdfRef(int number, int generation)
{
    public int Number { get; } = number;
    public int Generation { get; } = generation;
    public override string ToString() => $"{Number} {Generation} R";
}

/// <summary>Valoare parsează a unei intrări de dicționar (pentru chei care ne interesează).</summary>
public readonly struct PdfValue
{
    public enum Kind { Null, Number, Name, Ref, Other }

    public Kind Type { get; }
    public long Number { get; }
    public string? Name { get; }
    public PdfRef Ref { get; }
    public string Raw { get; }

    private PdfValue(Kind type, long number = 0, string? name = null, PdfRef @ref = default, string raw = "")
    {
        Type = type; Number = number; Name = name; Ref = @ref; Raw = raw;
    }

    public static PdfValue FromRaw(string raw)
    {
        var t = raw.Trim();
        if (t.Length == 0 || t == "null") return new PdfValue(Kind.Null, raw: t);
        if (t == "true" || t == "false") return new PdfValue(Kind.Number, number: 0, raw: t); // tratat ca other
        if (t.StartsWith('/')) return new PdfValue(Kind.Name, name: t[1..], raw: t);
        if (Regex.IsMatch(t, @"^\d+\s+\d+\s+[Rr]$"))
        {
            var m = Regex.Match(t, @"^(\d+)\s+(\d+)\s+[Rr]$");
            return new PdfValue(Kind.Ref, @ref: new PdfRef(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)), raw: t);
        }
        if (long.TryParse(t, out var n)) return new PdfValue(Kind.Number, number: n, raw: t);
        return new PdfValue(Kind.Other, raw: t);
    }
}

/// <summary>
/// Dicționar PDF păstrat ca text brut: fiecare cheie are valoarea sa exactă
/// așa cum apărea în fișier. Reprezintă baza pentru copiereaintrări în
/// actualizarea incrementală (AcroForm, catalog) fără a rezolva structuri complexe.
/// </summary>
public sealed class PdfDict
{
    public List<KeyValuePair<string, string>> Entries { get; } = [];

    public PdfDict() { }

    public static PdfDict FromText(string text)
    {
        var dict = new PdfDict();
        var entries = DictSplitter.SplitEntries(text);
        foreach (var (key, raw) in entries)
            dict.Set(key, raw);
        return dict;
    }

    public void Set(string key, string raw)
    {
        for (int i = 0; i < Entries.Count; i++)
        {
            if (Entries[i].Key == key) { Entries[i] = new KeyValuePair<string, string>(key, raw); return; }
        }
        Entries.Add(new KeyValuePair<string, string>(key, raw));
    }

    public bool Contains(string key) => Entries.Any(e => e.Key == key);
    public string? GetRaw(string key) => Entries.FirstOrDefault(e => e.Key == key).Value;
    public PdfValue GetValue(string key) => PdfValue.FromRaw(GetRaw(key) ?? "");
    public PdfRef? GetRef(string key) { var v = GetValue(key); return v.Type == PdfValue.Kind.Ref ? v.Ref : null; }
    public string? GetName(string key) { var v = GetValue(key); return v.Type == PdfValue.Kind.Name ? v.Name : null; }

    public override string ToString() => "<< " + string.Join(" ", Entries.Select(e => $"/{e.Key} {e.Value}")) + " >>";
}

/// <summary>
/// Împarte textul interior al unui dicționar (fără antetul «&lt;&lt;» și «&gt;&gt;»)
/// în perechi (cheie, valoare brută). Suportează nume, referințe, numere,
/// șiruri literal/ hex, array-uri și dicționare imbricate (echilibrate),
/// precum și șiruri care conțin «/», «&lt;» sau paranteze.
/// </summary>
internal static class DictSplitter
{
    public static List<KeyValuePair<string, string>> SplitEntries(string text)
    {
        var result = new List<KeyValuePair<string, string>>();
        int i = 0, n = text.Length;
        while (i < n)
        {
            SkipWhitespace(text, ref i);
            if (i >= n) break;
            if (text[i] != '/') { i++; continue; }
            int keyStart = i + 1, keyEnd = keyStart;
            while (keyEnd < n && IsNameChar(text[keyEnd])) keyEnd++;
            if (keyEnd == keyStart) { i++; continue; }
            var key = text[keyStart..keyEnd];
            i = keyEnd;
            SkipWhitespace(text, ref i);
            var rawStart = i;
            var rawEnd = ReadValue(text, ref i);
            if (i > rawStart)
                result.Add(new KeyValuePair<string, string>(key, text[rawStart..i]));
            else
            {
                i = rawEnd; // valoare goală / recunoaștere eșuată
                result.Add(new KeyValuePair<string, string>(key, ""));
            }
        }
        return result;
    }

    /// <summary>Citește o valoare de la poziția curentă; întoarce sfârșitul valorii.</summary>
    private static int ReadValue(string t, ref int i)
    {
        int n = t.Length;
        if (i >= n) return i;
        char c = t[i];
        if (c == '/') // nume
        {
            int j = i + 1;
            while (j < n && IsNameChar(t[j])) j++;
            i = j;
            return i;
        }
        if (c == '(') return SkipLiteralString(t, ref i);
        if (c == '<')
        {
            if (i + 1 < n && t[i + 1] == '<') return SkipBalanced(t, ref i, '<', '>');
            int j = t.IndexOf('>', i);
            i = j < 0 ? n : j + 1;
            return i;
        }
        if (c == '[') return SkipBalanced(t, ref i, '[', ']');
        // număr / referință / bool / null: citește până la următoarea „/”.
        while (i < n)
        {
            if (t[i] == '/') break;
            i++;
        }
        return i;
    }

    internal static int SkipLiteralString(string t, ref int i)
    {
        int depth = 0, j = i;
        while (j < t.Length)
        {
            char c = t[j];
            if (c == '\\' && j + 1 < t.Length) { j += 2; continue; }
            if (c == '(') depth++;
            else if (c == ')') { depth--; if (depth == 0) { j++; break; } }
            j++;
        }
        i = j;
        return i;
    }

    private static int SkipBalanced(string t, ref int i, char open, char close)
    {
        int depth = 0, j = i;
        while (j < t.Length)
        {
            char c = t[j];
            if (c == '(') { j = SkipLiteralString(t, ref j); continue; }
            if (c == '<' && j + 1 < t.Length && t[j + 1] == '<') { depth++; j += 2; continue; }
            if (c == '>' && j + 1 < t.Length && t[j + 1] == '>') { depth--; j += 2; if (depth == 0) break; continue; }
            if (c == open && depth == 0) { depth++; j++; continue; }
            if (c == close) { depth--; j++; if (depth == 0) break; continue; }
            j++;
        }
        i = j;
        return i;
    }

    private static void SkipWhitespace(string t, ref int i)
    {
        while (i < t.Length && (t[i] == ' ' || t[i] == '\n' || t[i] == '\r' || t[i] == '\t' || t[i] == '\0' || t[i] == '\f')) i++;
    }

    private static bool IsNameChar(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '*' or '+' or '-' or '.' or '~';
}

/// <summary>
/// Parser PDF minimal pentru semnare (pasul 4 din planul standalone).
/// Urmează startxref, citește xref clasic (secțiuni + trailer) sau xref
/// stream (PDF 1.5+), object streams (FlateDecode) și expune obiectele ca
/// text brut — baza pentru o actualizare incrementală fără a rezolva
/// întreg conținutul documentului.
/// </summary>
public sealed class PdfParser
{
    private readonly byte[] _data;
    private readonly Dictionary<int, XrefEntry> _entries = [];   // număr obiect → intrare xref
    private readonly Dictionary<int, byte[]> _objStmData = [];   // număr stream gazdă → date decodate

    /// <summary>Intrare în tabelul xref.</summary>
    public sealed class XrefEntry
    {
        public long Offset;          // pentru tip 1: offset în fișier
        public int Generation;
        public int Type;             // 0 liber, 1 normal, 2 în object stream
        public int ObjStmNumber;     // pentru tip 2: numărul obiectului stream-gazdă
        public int Index;            // pentru tip 2: index al obiectului în stream
    }

    public PdfDict Catalog { get; private set; } = new();
    public PdfRef RootRef { get; private set; }
    public PdfRef? AcroFormRef { get; private set; }
    public PdfDict? DirectAcroForm { get; private set; }
    public long OldStartxrefOffset { get; private set; }
    public int MaxObjectNumber { get; private set; }

    /// <summary>PDF-ul este criptat (dicționar /Encrypt în trailer sau într-o secțiune /Prev).</summary>
    public bool IsEncrypted { get; private set; }

    /// <summary>Toate intrările xref — pentru copierea lor în actualizarea incrementală.</summary>
    public IReadOnlyDictionary<int, XrefEntry> AllEntries => _entries;

    /// <summary>
    /// Lanțul de referințe de la /Pages până la ultima pagină — nodurile din
    /// drum sunt rescrise cu generație nouă când se adaugă o interfață pe pagină.
    /// </summary>
    public IReadOnlyList<PdfRef> PageChain()
    {
        var pages = Catalog.GetRef("Pages");
        if (pages is null) return [];
        var result = FindChain(pages.Value, []);
        return result ?? [];
    }

    private List<PdfRef>? FindChain(PdfRef node, List<PdfRef> prefix)
    {
        var dict = GetDictionary(node.Number);
        if (dict is null) return null;
        if (dict.GetName("Type") == "Page")
        {
            prefix.Add(node);
            return prefix;
        }
        var kids = dict.GetRaw("Kids");
        if (kids is null) return null;
        // Parcurgem TOATE ramurile și păstrăm ultima — lanțul trebuie să ducă la
        // ultima pagină a documentului (locul unde se atașează interfața de semnătură).
        List<PdfRef>? found = null;
        foreach (var kid in ParseRefArray(kids))
        {
            var next = new List<PdfRef>(prefix) { node };
            var deeper = FindChain(kid, next);
            if (deeper is not null) found = deeper;
        }
        return found;
    }

    private PdfParser(byte[] data) => _data = data;

    public static PdfParser Parse(byte[] data)
    {
        var parser = new PdfParser(data);
        parser.ParseChain();
        return parser;
    }

    private void ParseChain()
    {
        long offset = FindLastStartxref();
        if (offset <= 0)
            throw new PdfParseException("Could not find startxref; the PDF may be corrupt.");
        OldStartxrefOffset = offset;
        PdfDict trailer = ParseSection(offset, overwrite: true);
        var root = trailer.GetRef("Root");
        if (root is null) throw new PdfParseException("The PDF trailer does not contain /Root.");
        RootRef = root.Value;
        Catalog = GetDictionary(root.Value.Number) ?? new PdfDict();
        AcroFormRef = Catalog.GetRef("AcroForm");
        var acroFormRaw = Catalog.GetRaw("AcroForm")?.Trim();
        if (AcroFormRef is null && acroFormRaw is { Length: >= 4 } &&
            acroFormRaw.StartsWith("<<", StringComparison.Ordinal) &&
            acroFormRaw.EndsWith(">>", StringComparison.Ordinal))
            DirectAcroForm = PdfDict.FromText(acroFormRaw[2..^2]);
        foreach (var num in _entries.Keys)
            MaxObjectNumber = Math.Max(MaxObjectNumber, num);
    }

    private long FindLastStartxref()
    {
        byte[] needle = "startxref"u8.ToArray();
        int from = Math.Max(0, _data.Length - 65536);
        for (int i = _data.Length - needle.Length; i >= from; i--)
        {
            bool match = true;
            for (int j = 0; j < needle.Length; j++)
                if (_data[i + j] != needle[j]) { match = false; break; }
            if (match)
            {
                // Numărul urmează imediat după „startxref”, despărțit de
                // newline/spații; citește doar cifrele, până la primul
                // caracter care nu este cifră (ex. „%%EOF”).
                int pos = i + needle.Length;
                while (pos < _data.Length && (_data[pos] == (byte)'\r' || _data[pos] == (byte)'\n' || _data[pos] == (byte)' ')) pos++;
                int end = pos;
                while (end < _data.Length && _data[end] >= (byte)'0' && _data[end] <= (byte)'9') end++;
                return end > pos ? long.Parse(Encoding.Latin1.GetString(_data, pos, end - pos)) : 0;
            }
        }
        return 0;
    }

    private string AsciiAt(int offset, int maxLen)
    {
        int end = Math.Min(offset + maxLen, _data.Length);
        if (offset < 0 || offset >= end) return "";
        // Latin1: fiecare byte devine exact un caracter — objectele rescrise
        // în actualizarea incrementală își păstrează octeții identici.
        return Encoding.Latin1.GetString(_data, offset, end - offset);
    }

    // ── Secțiuni xref ──

    private PdfDict ParseSection(long offset, bool overwrite)
    {
        if (offset <= 0 || offset >= _data.Length)
            throw new PdfParseException("Invalid xref offset.");
        PdfDict trailer = AsciiAt((int)offset, 4) == "xref"
            ? ParseClassicSection(offset, overwrite)
            : ParseXrefStreamSection(offset, overwrite);
        if (trailer.Contains("Encrypt")) IsEncrypted = true;
        return trailer;
    }

    private PdfDict ParseClassicSection(long offset, bool overwrite)
    {
        string text = AsciiAt((int)offset, _data.Length - (int)offset);
        int n = text.Length;
        int i = 4; // după „xref”
        PdfDict trailer = new();
        while (i < n)
        {
            while (i < n && char.IsWhiteSpace(text[i])) i++;
            if (i >= n) break;
            if (text.AsSpan(i).StartsWith("trailer", StringComparison.Ordinal))
            {
                int t = text.IndexOf('<', i);
                if (t >= 0)
                {
                    int tEnd = FindDictEnd(text, t);
                    trailer = PdfDict.FromText(text[(t + 2)..(tEnd - 2)]); // fără „>>”-ul de închidere
                }
                break;
            }
            // antetul de subsecțiune: două întregi despărțiți de orice
            // alb-albe (incluzând newline-uri între antet și intrări)
            if (!TryReadInt(text, ref i, out int start) ||
                !TryReadInt(text, ref i, out int count)) break;
            i = SkipSpaces(text, i);
            for (int e = 0; e < count; e++)
            {
                if (i + 20 > n) break;
                string entry = text[i..(i + 20)];
                i += 20;
                char status = entry[17];
                if (status != 'n') continue; // intrări libere: ignorate
                if (!long.TryParse(entry[..10], out long off)) continue;
                int gen = int.TryParse(entry[11..16], out int g) ? g : 0;
                SetEntry(start + e, new XrefEntry { Offset = off, Generation = gen, Type = 1 }, overwrite);
            }
        }
        HandlePrevAndXRefStm(trailer, overwrite);
        return trailer;
    }

    private void HandlePrevAndXRefStm(PdfDict trailer, bool overwrite)
    {
        var stm = trailer.GetValue("XRefStm");
        if (stm.Type == PdfValue.Kind.Number)
            ParseSection((long)stm.Number, overwrite: true); // stream mai nou decât secția clasică
        var prev = trailer.GetValue("Prev");
        if (prev.Type == PdfValue.Kind.Number)
            ParseSection((long)prev.Number, overwrite: false);
    }

    private void SetEntry(int num, XrefEntry entry, bool overwrite)
    {
        if (overwrite || !_entries.ContainsKey(num)) _entries[num] = entry;
    }

    private static int SkipSpaces(string t, int i)
    {
        while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
        return i;
    }

    /// <summary>Citește un întreg de la poziția curentă (sărind peste alb-albe);
    /// întoarce false dacă nu există cifre. Pozția se avansează peste cifre.</summary>
    private static bool TryReadInt(string t, ref int i, out int value)
    {
        i = SkipSpaces(t, i);
        int start = i;
        while (i < t.Length && t[i] >= '0' && t[i] <= '9') i++;
        if (i == start) { value = 0; return false; }
        value = int.Parse(t[start..i]);
        return true;
    }

    /// <summary>Întoarce indicele de după „»>>« care închide dicționarul de la
    /// „«&lt;&lt;»; felia conținutului intern este [lt+2 .. întors-2].</summary>
    private static int FindDictEnd(string t, int doubleLt)
    {
        int depth = 0, i = doubleLt;
        while (i < t.Length - 1)
        {
            if (t[i] == '<' && t[i + 1] == '<') { depth++; i += 2; continue; }
            if (t[i] == '>' && t[i + 1] == '>')
            {
                depth--; i += 2;
                if (depth == 0) return i;
                continue;
            }
            if (t[i] == '(') { int j = i; i = DictSplitter.SkipLiteralString(t, ref j); continue; }
            i++;
        }
        return t.Length;
    }

    // ── Xref stream ──

    private PdfDict ParseXrefStreamSection(long offset, bool overwrite)
    {
        var (dict, data) = ReadStreamObject(offset);
        if (data is null || data.Length == 0)
            throw new PdfParseException("The xref stream has no content.");
        byte[] decoded = DecodeFlate(dict, data);

        if (!dict.Contains("W")) throw new PdfParseException("The xref stream does not contain /W.");
        int[] w = ParseIntArray(dict.GetRaw("W")!);
        if (w.Length != 3 || w[0] < 1) throw new PdfParseException("Invalid /W in the xref stream.");

        int[] index;
        if (dict.Contains("Index"))
            index = ParseIntArray(dict.GetRaw("Index")!);
        else
        {
            var size = dict.GetValue("Size");
            index = size.Type == PdfValue.Kind.Number ? [0, (int)size.Number] : [];
        }

        int pos = 0, entrySize = w[0] + w[1] + w[2];
        for (int p = 0; p + 1 < index.Length; p += 2)
        {
            int start = index[p], count = index[p + 1];
            for (int c = 0; c < count; c++)
            {
                if (pos + entrySize > decoded.Length) break;
                int type = ReadBeInt(decoded, pos, w[0]);
                int f2 = ReadBeInt(decoded, pos + w[0], w[1]);
                int f3 = ReadBeInt(decoded, pos + w[0] + w[1], w[2]);
                pos += entrySize;
                int objNum = start + c;
                if (type == 1)
                    SetEntry(objNum, new XrefEntry { Offset = f2, Generation = f3, Type = 1 }, overwrite);
                else if (type == 2)
                    SetEntry(objNum, new XrefEntry { ObjStmNumber = f2, Index = f3, Type = 2 }, overwrite);
            }
        }
        HandlePrevAndXRefStm(dict, overwrite);
        return dict;
    }

    private static int ReadBeInt(byte[] d, int pos, int len)
    {
        int v = 0;
        for (int i = 0; i < len; i++) v = (v << 8) | d[pos + i];
        return v;
    }

    private static int[] ParseIntArray(string raw)
    {
        var t = raw.Trim();
        if (t.StartsWith('[') && t.EndsWith(']')) t = t[1..^1];
        var parts = t.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        var result = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++) result[i] = int.Parse(parts[i]);
        return result;
    }

    /// <summary>Citește obiectul de la offset: dicționarul și eventual datele stream-ului.</summary>
    private (PdfDict Dict, byte[]? StreamData) ReadStreamObject(long offset)
    {
        string text = AsciiAt((int)offset, _data.Length - (int)offset);
        int objPos = text.IndexOf("obj", StringComparison.Ordinal);
        if (objPos < 0) throw new PdfParseException("Invalid PDF object at the specified offset.");
        int bodyStart = SkipEol(text, objPos + 3);
        int lt = text.IndexOf("<<", bodyStart, StringComparison.Ordinal);
        if (lt < 0) throw new PdfParseException("The PDF object does not contain a dictionary.");
        int dictEnd = FindDictEnd(text, lt);
        var dict = PdfDict.FromText(text[(lt + 2)..(dictEnd - 2)]); // fără „>>”-ul de închidere

        int after = SkipSpaces(text, dictEnd);
        if (!text.AsSpan(after).StartsWith("stream", StringComparison.Ordinal))
            return (dict, null);
        int dataStart = SkipEol(text, after + 6);
        int endStream = IndexOfWord(text, "endstream", dataStart);
        if (endStream < 0) endStream = text.Length;
        // elimină EOL-ul de dinaintea lui „endstream”
        int dataEnd = endStream;
        while (dataEnd > dataStart && (text[dataEnd - 1] == '\r' || text[dataEnd - 1] == '\n')) dataEnd--;
        byte[] data = new byte[dataEnd - dataStart];
        Array.Copy(_data, offset + dataStart, data, 0, data.Length);
        return (dict, data);
    }

    private static int SkipEol(string t, int i)
    {
        while (i < t.Length && (t[i] == '\r' || t[i] == '\n')) i++;
        if (i < t.Length && t[i] == ' ') i++; // unele scriitori pun și spațiu după EOL
        return i;
    }

    private static int IndexOfWord(string t, string word, int from)
    {
        for (int i = Math.Max(0, from); i <= t.Length - word.Length; i++)
            if (t.AsSpan(i, word.Length).SequenceEqual(word.AsSpan()))
                return i;
        return -1;
    }

    /// <summary>Dezimprimă datele stream-ului (zlib/FlateDecode); alt tip de filtru → eroare.</summary>
    private static byte[] DecodeFlate(PdfDict dict, byte[] data)
    {
        if (!dict.Contains("Filter")) return data; // nesuportat: date brute
        string filter = dict.GetRaw("Filter") ?? "";
        if (!filter.Contains("FlateDecode"))
            throw new PdfParseException("Only FlateDecode streams are supported for signing.");
        try
        {
            using var input = new MemoryStream(data, 2, data.Length - 2); // skip antet zlib
            using var deflation = new System.IO.Compression.DeflateStream(input, System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            deflation.CopyTo(output);
            return output.ToArray();
        }
        catch (System.IO.EndOfStreamException)
        {
            // fără antet zlib: încearcă deflate brut
            using var input = new MemoryStream(data);
            using var deflation = new System.IO.Compression.DeflateStream(input, System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            deflation.CopyTo(output);
            return output.ToArray();
        }
    }

    // ── Acces la obiecte ──

    /// <summary>Dicționarul obiectului (tip 1 din fișier sau tip 2 din object stream).</summary>
    public PdfDict? GetDictionary(int num)
    {
        if (!_entries.TryGetValue(num, out var entry)) return null;
        if (entry.Type == 1)
        {
            var (dict, _) = ReadStreamObject(entry.Offset);
            return dict;
        }
        string? text = GetObjStmObjectText(num);
        if (text is null) return null;
        int lt = text.IndexOf("<<", StringComparison.Ordinal);
        if (lt < 0) return null;
        int dictEnd = FindDictEnd(text, lt);
        return PdfDict.FromText(text[(lt + 2)..(dictEnd - 2)]); // fără „>>”-ul de închidere
    }

    public PdfDict? GetDictionary(PdfRef r) => GetDictionary(r.Number);

    /// <summary>Returns the raw value body of a non-stream indirect object.</summary>
    public string? GetRawObject(PdfRef reference)
    {
        if (!_entries.TryGetValue(reference.Number, out var entry)) return null;
        if (entry.Type == 2) return GetObjStmObjectText(reference.Number)?.Trim();
        if (entry.Type != 1 || entry.Offset < 0 || entry.Offset >= _data.Length) return null;

        var text = Encoding.Latin1.GetString(_data, (int)entry.Offset, _data.Length - (int)entry.Offset);
        int bodyStart = text.IndexOf("obj", StringComparison.Ordinal);
        if (bodyStart < 0) return null;
        bodyStart += 3;
        int bodyEnd = text.IndexOf("endobj", bodyStart, StringComparison.Ordinal);
        return bodyEnd < 0 ? null : text[bodyStart..bodyEnd].Trim();
    }

    /// <summary>Textul brut al unui obiect aflat într-un object stream (FlateDecode).</summary>
    private string? GetObjStmObjectText(int num)
    {
        if (!_entries.TryGetValue(num, out var entry) || entry.Type != 2) return null;
        byte[] data = GetObjStmData(entry.ObjStmNumber);
        string header = Encoding.Latin1.GetString(data, 0, Math.Min(data.Length, 16384));
        var tokens = header.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 4) return null;
        int count = int.Parse(tokens[1]);
        var offsets = new Dictionary<int, long>();
        int pos = 2;
        for (int i = 0; i < count && pos + 1 < tokens.Length; i++)
        {
            if (!int.TryParse(tokens[pos], out int objNum)) break;
            if (!long.TryParse(tokens[pos + 1], out long off)) break;
            offsets[objNum] = off;
            pos += 2;
        }
        if (!offsets.TryGetValue(num, out long objStart)) return null;
        long objEnd = data.Length;
        foreach (var o in offsets.Values)
            if (o > objStart && o < objEnd) objEnd = o;
        return Encoding.Latin1.GetString(data, (int)objStart, (int)(objEnd - objStart));
    }

    private byte[] GetObjStmData(int streamNum)
    {
        if (_objStmData.TryGetValue(streamNum, out var cached)) return cached;
        if (!_entries.TryGetValue(streamNum, out var entry) || entry.Type != 1)
            throw new PdfParseException($"Object stream {streamNum} is missing from the xref table.");
        var (dict, data) = ReadStreamObject(entry.Offset);
        if (data is null) throw new PdfParseException("The object stream has no content.");
        byte[] decoded = DecodeFlate(dict, data);
        _objStmData[streamNum] = decoded;
        return decoded;
    }

    // ── Arborele paginilor ──

    /// <summary>Ultima pagină din /Pages — locul unde se atașează un nou câmp de semnătură.</summary>
    public PdfRef? FindLastPage()
    {
        var pages = Catalog.GetRef("Pages");
        return pages is null ? null : WalkPages(pages.Value);
    }

    private PdfRef? WalkPages(PdfRef node)
    {
        var dict = GetDictionary(node.Number);
        if (dict is null) return null;
        if (dict.GetName("Type") == "Page") return node;
        var kids = dict.GetRaw("Kids");
        if (kids is null) return null;
        PdfRef? last = null;
        foreach (var kid in ParseRefArray(kids))
        {
            var found = WalkPages(kid);
            if (found is not null) last = found;
        }
        return last;
    }

    private static List<PdfRef> ParseRefArray(string raw)
    {
        var result = new List<PdfRef>();
        var t = raw.Trim();
        if (t.StartsWith('[') && t.EndsWith(']')) t = t[1..^1];
        foreach (System.Text.RegularExpressions.Match m in
            System.Text.RegularExpressions.Regex.Matches(t, @"(\d+)\s+(\d+)\s+[Rr]"))
            result.Add(new PdfRef(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)));
        return result;
    }
}
