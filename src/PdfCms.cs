using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Synbai.Office;

/// <summary>
/// Construirea și citirea CMS/PKCS#7 în DER, manual (bazat pe codul validat
/// în cmstest): fără hook de pre-hash-are în System.Security.Cryptography.Pkcs,
/// messageDigest = SHA-256 peste porțiile din /ByteRange, exact ca în PAdES.
/// Semnătura: RSA-SHA256 peste hash-ul atributelor autentificați [0] IMPLICIT.
/// </summary>
internal static class PdfCms
{
    public const string OidData = "1.2.840.113549.1.7.1";
    public const string OidSignedData = "1.2.840.113549.1.7.2";
    public const string OidSha256 = "2.16.840.1.101.3.4.2.1";
    public const string OidRsaEncryption = "1.2.840.113549.1.1.1";
    public const string OidContentType = "1.2.840.113549.1.9.3";
    public const string OidMessageDigest = "1.2.840.113549.1.9.4";
    public const string OidSigningTime = "1.2.840.113549.1.9.5";

    /// <summary>Creează CMS-ul detacat (fără conținut încorporat) peste un digest dat.</summary>
    public static byte[] Build(byte[] contentHash, X509Certificate2 certificate, RSA rsa, DateTimeOffset signingTime)
    {
        byte[] attrsDer = BuildAttributes(contentHash, signingTime);
        // CMS signs the complete DER SET OF SignedAttributes. SignData performs
        // the one required SHA-256 operation; signing a pre-hashed value here
        // would hash it a second time and produce an invalid CMS signature.
        byte[] signature = rsa.SignData(attrsDer, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        byte[] signerInfo = BuildSignerInfo(certificate, signature, attrsDer);
        byte[] signedData = BuildSignedData(signerInfo, certificate);
        return BuildContentInfo(signedData);
    }

    // ── Construire (RFC 5652) ──

    /// <summary>DER SET OF SignedAttributes, canonically sorted as required by DER.</summary>
    private static byte[] BuildAttributes(byte[] contentHash, DateTimeOffset signingTime)
    {
        var attrs = new List<byte[]>
        {
            Sequence(Oid(OidContentType), SetOf(Oid(OidData))),
            Sequence(Oid(OidMessageDigest), SetOf(OctetString(contentHash))),
            Sequence(Oid(OidSigningTime), SetOf(UtcTime(signingTime))),
        };
        var ordered = attrs.OrderBy(a => Convert.ToHexString(a), StringComparer.Ordinal).ToArray();
        return SetOf(ordered);
    }

    private static byte[] BuildSignerInfo(X509Certificate2 cert, byte[] signature, byte[] attrsDer)
    {
        var result = new List<byte[]> { Integer(1) };

        // issuerAndSerialNumber: identitate byte-cu-byte din DER-ul certificatului
        var der = cert.RawData;
        var certReader = new AsnReader(der, AsnEncodingRules.DER);
        var certSeq = certReader.ReadSequence();       // Certificate
        var tbs = certSeq.ReadSequence();              // TBSCertificate
        var vt = tbs.PeekTag();                        // version [0] e opțional
        if (vt.TagClass == TagClass.ContextSpecific && vt.TagValue == 0)
            tbs.ReadEncodedValue();                    // skip version [0]
        var serialTlv = tbs.ReadEncodedValue().ToArray();
        tbs.ReadSequence();                            // signature (AlgorithmIdentifier)
        var issuerTlv = tbs.ReadEncodedValue().ToArray();
        result.Add(Sequence(issuerTlv, serialTlv));

        result.Add(Sequence(Oid(OidSha256), Tlv(0x05, Array.Empty<byte>())));
        AsnDecoder.ReadEncodedValue(attrsDer, AsnEncodingRules.DER,
            out int attrsContentOffset, out int attrsContentLength, out _);
        result.Add(Tlv(0xA0, attrsDer.AsSpan(attrsContentOffset, attrsContentLength).ToArray()));
        result.Add(Sequence(Oid(OidRsaEncryption), Tlv(0x05, Array.Empty<byte>())));
        result.Add(OctetString(signature));
        return Sequence(result.ToArray());
    }

    private static byte[] BuildSignedData(byte[] signerInfoDer, X509Certificate2 cert)
    {
        var result = new List<byte[]>
        {
            Integer(1),
            SetOf(Sequence(Oid(OidSha256), Tlv(0x05, Array.Empty<byte>()))),
            Sequence(Oid(OidData)),                    // encapContentInfo, fără conținut (detacat)
            Tlv(0xA0, cert.RawData),                   // certificates [0] IMPLICIT (un singur certificat, direct)
            SetOf(signerInfoDer),
        };
        return Sequence(result.ToArray());
    }

    private static byte[] BuildContentInfo(byte[] signedDataDer)
    {
        return Sequence(
            Oid(OidSignedData),
            Tlv(0xA0, signedDataDer)                   // [0] EXPLICIT
        );
    }

    // ── TLV de bază ──

    public static byte[] Tlv(byte tag, byte[] content)
    {
        using var ms = new MemoryStream();
        ms.WriteByte(tag);
        if (content.Length < 0x80)
            ms.WriteByte((byte)content.Length);
        else
        {
            var lenBytes = new List<byte>();
            int n = content.Length;
            while (n > 0) { lenBytes.Insert(0, (byte)(n & 0xFF)); n >>= 8; }
            ms.WriteByte((byte)(0x80 | lenBytes.Count));
            ms.Write(lenBytes.ToArray());
        }
        ms.Write(content);
        return ms.ToArray();
    }

    private static byte[] Integer(BigInteger value)
    {
        if (value.IsZero) return Tlv(0x02, new byte[] { 0 });
        var bytes = value.ToByteArray(); // little-endian
        Array.Reverse(bytes);            // -> big-endian
        int start = 0;
        while (start < bytes.Length - 1 && bytes[start] == 0) start++;
        if (start > 0) bytes = bytes[start..];
        if (value.Sign >= 0 && (bytes[0] & 0x80) != 0)
            bytes = new byte[] { 0x00 }.Concat(bytes).ToArray();
        else if (value.Sign < 0 && (bytes[0] & 0x80) == 0)
            bytes = new byte[] { 0xFF }.Concat(bytes).ToArray();
        return Tlv(0x02, bytes);
    }

    private static byte[] OctetString(byte[] data) => Tlv(0x04, data);

    private static byte[] Oid(string oid)
    {
        var parts = oid.Split('.').Select(int.Parse).ToArray();
        var content = new List<byte>();
        content.Add((byte)(40 * parts[0] + parts[1]));
        for (int i = 2; i < parts.Length; i++)
        {
            int v = parts[i];
            var stack = new Stack<byte>();
            stack.Push((byte)(v & 0x7F));
            v >>= 7;
            while (v > 0) { stack.Push((byte)(0x80 | (v & 0x7F))); v >>= 7; }
            content.AddRange(stack);
        }
        return Tlv(0x06, content.ToArray());
    }

    private static byte[] UtcTime(DateTimeOffset dto)
    {
        string s = dto.ToUniversalTime().ToString("yyMMddHHmmssZ");
        return Tlv(0x17, Encoding.ASCII.GetBytes(s));
    }

    private static byte[] Sequence(params byte[][] elements)
    {
        var content = new List<byte>();
        foreach (var e in elements) content.AddRange(e);
        return Tlv(0x30, content.ToArray());
    }

    private static byte[] SetOf(params byte[][] elements)
    {
        var content = new List<byte>();
        foreach (var e in elements) content.AddRange(e);
        return Tlv(0x31, content.ToArray());
    }

    // ── Citire (pentru verificare) ──

    /// <summary>Citește următorul TLV de la „pos”; întoarce tagul și actualizează pozițiile.</summary>
    private static Asn1Tag NextTlv(ReadOnlySpan<byte> s, int pos, out int contentStart, out int contentLen, out int nextPos)
    {
        var tag = AsnDecoder.ReadEncodedValue(s[pos..], AsnEncodingRules.DER, out int co, out int cl, out int consumed);
        contentStart = pos + co;
        contentLen = cl;
        nextPos = pos + consumed;
        return tag;
    }

    /// <summary>Extrage messageDigest, semnătura și atributele autentificate dintr-un CMS.</summary>
    public static (byte[] Digest, byte[] Signature, byte[] Attrs, X509Certificate2? Certificate) Parse(byte[] cms)
    {
        var s = cms.AsSpan();
        int pos = 0;

        // ContentInfo ::= SEQUENCE { OID, [0] }
        NextTlv(s, pos, out int ciStart, out int ciLen, out pos);
        var ci = s[ciStart..(ciStart + ciLen)];
        int cpos = 0;
        NextTlv(ci, cpos, out _, out _, out cpos);                   // OID (signedData) — skip
        NextTlv(ci, cpos, out int sd0Start, out int sd0Len, out _);  // [0] EXPLICIT
        var sdTlv = ci[sd0Start..(sd0Start + sd0Len)];               // SignedData (cu antet 30)
        NextTlv(sdTlv, 0, out int sdStart, out int sdLen, out _);
        var sd = sdTlv[sdStart..(sdStart + sdLen)];

        // SignedData ::= SEQUENCE { version, digestAlgorithms, encapContentInfo, [certificates]?, signerInfos }
        int spos = 0;
        NextTlv(sd, spos, out _, out _, out spos);    // INTEGER version
        NextTlv(sd, spos, out _, out _, out spos);    // SET OF digestAlgorithms
        NextTlv(sd, spos, out _, out _, out spos);    // SEQUENCE encapContentInfo
        var afterEncap = NextTlv(sd, spos, out int ceStart, out int ceLen, out spos);
        int sicStart, sicLen;
        X509Certificate2? cert = null;
        if (afterEncap.TagClass == TagClass.ContextSpecific)
        {
            // [0] certificates — conținutul TLV [0] e certificatul direct (formă IMPLICIT,
            // un singur element); urmat de SET OF signerInfos.
            // Atenție: ceStart/ceLen (citite mai sus) sunt deja conținutul câmpului [0].
            cert = X509CertificateLoader.LoadCertificate(sd[ceStart..(ceStart + ceLen)].ToArray());
            NextTlv(sd, spos, out sicStart, out sicLen, out _);
        }
        else
        {
            sicStart = ceStart;
            sicLen = ceLen;
        }
        var sic = sd[sicStart..(sicStart + sicLen)];
        int qpos = 0;
        NextTlv(sic, qpos, out int siStart, out int siLen, out _);
        var si = sic[siStart..(siStart + siLen)];

        // SignerInfo ::= SEQUENCE { version, issuerAndSerial, digestAlgorithm, [0] attrs, sigAlg, signature }
        int q = 0;
        NextTlv(si, q, out _, out _, out q);
        NextTlv(si, q, out _, out _, out q);
        NextTlv(si, q, out _, out _, out q);
        NextTlv(si, q, out int aStart, out int aLen, out q);
        var attrs = si[aStart..(aStart + aLen)];
        NextTlv(si, q, out _, out _, out q);
        NextTlv(si, q, out int sigStart, out int sigLen, out _);
        var signature = si[sigStart..(sigStart + sigLen)];

        byte[] digest = FindMessageDigest(attrs);
        return (digest, signature.ToArray(), attrs.ToArray(), cert);
    }

    private static byte[] FindMessageDigest(ReadOnlySpan<byte> attrs)
    {
        int pos = 0;
        while (pos < attrs.Length)
        {
            NextTlv(attrs, pos, out int st, out int ln, out pos);
            var at = attrs[st..(st + ln)];
            string oid = AsnDecoder.ReadObjectIdentifier(at, AsnEncodingRules.DER, out int oidConsumed);
            if (oid == OidMessageDigest)
            {
                var rest = at[oidConsumed..];
                NextTlv(rest, 0, out int vStart, out int vLen, out _);  // SET OF
                var set = rest[vStart..(vStart + vLen)];
                NextTlv(set, 0, out int dStart, out int dLen, out _);   // OCTET STRING
                return set[dStart..(dStart + dLen)].ToArray();
            }
        }
        return Array.Empty<byte>();
    }
}
