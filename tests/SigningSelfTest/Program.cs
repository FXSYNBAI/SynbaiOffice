using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Synbai.Office;

using var rsa = RSA.Create(2048);
var request = new CertificateRequest("CN=Synbai Office signing regression test", rsa,
    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));

foreach (var flavor in new[] { "none", "direct-acroform", "indirect-fields" })
{
    byte[] original = BuildPdf(flavor);
    byte[] onceSigned = new PdfSigner(original, certificate).Sign("Audit Signer", "Regression check");
    ValidatePdfSignature(onceSigned, certificate, expectedSignatures: 1);
    byte[] twiceSigned = new PdfSigner(onceSigned, certificate).Sign("Audit Signer 2", "Second signature");
    ValidatePdfSignature(twiceSigned, certificate, expectedSignatures: 2,
        preserveExistingTextField: flavor == "indirect-fields");
    Console.WriteLine($"PASS {flavor}: direct/indirect AcroForm, repeated incremental signatures, CMS and ByteRange");
}

static void ValidatePdfSignature(byte[] pdf, X509Certificate2 expectedCertificate, int expectedSignatures,
    bool preserveExistingTextField = false)
{
    var parser = PdfParser.Parse(pdf);
    Assert(parser.PageChain().Count > 0, "Signed PDF page tree could not be parsed.");
    var formRef = parser.AcroFormRef ?? throw new Exception("AcroForm is not indirect after signing.");
    var form = parser.GetDictionary(formRef) ?? throw new Exception("AcroForm cannot be read.");
    var fieldRefs = Regex.Matches(form.GetRaw("Fields") ?? "", @"(\d+)\s+(\d+)\s+R")
        .Cast<Match>().Select(m => new PdfRef(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value))).ToArray();
    var signatureFields = fieldRefs.Select(r => (Ref: r, Dict: parser.GetDictionary(r)))
        .Where(x => x.Dict?.GetName("FT") == "Sig").ToArray();
    Assert(signatureFields.Length == expectedSignatures,
        $"Expected {expectedSignatures} signature fields; found {signatureFields.Length}.");
    if (preserveExistingTextField)
        Assert(fieldRefs.Any(r => parser.GetDictionary(r)?.GetName("FT") == "Tx"),
            "An existing non-signature AcroForm field was lost.");

    foreach (var (fieldRef, field) in signatureFields)
    {
        var signatureRef = field!.GetRef("V") ?? throw new Exception("Signature field lacks /V.");
        var widgetMatch = Regex.Match(field.GetRaw("Kids") ?? "", @"\[\s*(\d+)\s+(\d+)\s+R");
        Assert(widgetMatch.Success, "Signature field has no widget kid.");
        var widgetRef = new PdfRef(int.Parse(widgetMatch.Groups[1].Value), int.Parse(widgetMatch.Groups[2].Value));
        var widget = parser.GetDictionary(widgetRef) ?? throw new Exception("Signature widget cannot be read.");
        Assert(widget.GetName("Subtype") == "Widget" && widget.GetRef("Parent")?.Number == fieldRef.Number,
            "Signature widget is not attached to its signature field.");

        var signature = parser.GetDictionary(signatureRef) ?? throw new Exception("Signature dictionary cannot be read.");
        var byteRange = Regex.Match(signature.GetRaw("ByteRange") ?? "", @"\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        Assert(byteRange.Success, "Signature ByteRange is invalid.");
        long[] range = byteRange.Groups.Cast<Group>().Skip(1).Select(g => long.Parse(g.Value)).ToArray();
        Assert(range[0] == 0 && range[1] >= 0 && range[2] >= range[1] && range[3] >= 0 && range[2] + range[3] <= pdf.Length,
            "Signature ByteRange is outside the PDF bounds.");
        var contentsMatch = Regex.Match(signature.GetRaw("Contents") ?? "", @"^<([0-9A-Fa-f]+)>$");
        Assert(contentsMatch.Success, "Signature Contents is not a DER hex string.");
        byte[] cms = Convert.FromHexString(contentsMatch.Groups[1].Value);
        byte[] signedContent = new byte[checked((int)(range[1] + range[3]))];
        Buffer.BlockCopy(pdf, checked((int)range[0]), signedContent, 0, checked((int)range[1]));
        Buffer.BlockCopy(pdf, checked((int)range[2]), signedContent, checked((int)range[1]), checked((int)range[3]));
        ValidateCms(cms, signedContent, expectedCertificate);
    }
}

static void ValidateCms(byte[] cms, byte[] signedContent, X509Certificate2 expectedCertificate)
{
    var signedCms = new SignedCms(new ContentInfo(signedContent), detached: true);
    signedCms.Decode(cms);
    signedCms.CheckSignature(verifySignatureOnly: true);
    Assert(signedCms.SignerInfos.Count == 1 &&
           signedCms.SignerInfos[0].Certificate?.Thumbprint == expectedCertificate.Thumbprint,
        "System.Security.Cryptography.Pkcs could not verify the CMS signer.");

    byte[] expectedDigest = SHA256.HashData(signedContent);
    var root = new AsnReader(cms, AsnEncodingRules.DER);
    var contentInfo = root.ReadSequence();
    Assert(contentInfo.ReadObjectIdentifier() == "1.2.840.113549.1.7.2", "CMS ContentInfo OID is not signedData.");
    var explicitSignedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));
    var signedData = explicitSignedData.ReadSequence();
    Assert(signedData.ReadInteger() == 1, "Unexpected CMS SignedData version.");
    var digestAlgorithms = signedData.ReadSetOf();
    digestAlgorithms.ReadEncodedValue();
    var encapsulated = signedData.ReadSequence();
    Assert(encapsulated.ReadObjectIdentifier() == "1.2.840.113549.1.7.1" && !encapsulated.HasData,
        "CMS content is not detached data.");
    var certificates = signedData.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, true));
    using var embeddedCertificate = X509CertificateLoader.LoadCertificate(certificates.ReadEncodedValue().ToArray());
    Assert(embeddedCertificate.Thumbprint == expectedCertificate.Thumbprint, "CMS embeds a different signing certificate.");
    var signerInfos = signedData.ReadSetOf();
    var signer = signerInfos.ReadSequence();
    Assert(signer.ReadInteger() == 1, "Unexpected CMS SignerInfo version.");
    signer.ReadSequence(); // issuerAndSerialNumber
    signer.ReadSequence(); // digestAlgorithm
    var signedAttributes = signer.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, true));
    var attributes = new List<byte[]>();
    byte[]? messageDigest = null;
    bool hasValidSigningTime = false;
    var setWriter = new AsnWriter(AsnEncodingRules.DER);
    setWriter.PushSetOf();
    while (signedAttributes.HasData)
    {
        byte[] encodedAttribute = signedAttributes.ReadEncodedValue().ToArray();
        attributes.Add(encodedAttribute);
        setWriter.WriteEncodedValue(encodedAttribute);
        var attribute = new AsnReader(encodedAttribute, AsnEncodingRules.DER).ReadSequence();
        var oid = attribute.ReadObjectIdentifier();
        var values = attribute.ReadSetOf();
        if (oid == "1.2.840.113549.1.9.4") messageDigest = values.ReadOctetString();
        if (oid == "1.2.840.113549.1.9.5")
        {
            var timeTag = values.PeekTag();
            hasValidSigningTime = timeTag.HasSameClassAndValue(Asn1Tag.UtcTime) ||
                                  timeTag.HasSameClassAndValue(Asn1Tag.GeneralizedTime);
            values.ReadEncodedValue();
        }
    }
    setWriter.PopSetOf();
    Assert(attributes.Count >= 3, "CMS signed attributes are incomplete.");
    Assert(messageDigest is not null && messageDigest.SequenceEqual(expectedDigest), "CMS messageDigest differs from the PDF ByteRange digest.");
    Assert(hasValidSigningTime, "CMS signingTime is not a valid ASN.1 time.");
    signer.ReadSequence(); // signatureAlgorithm
    byte[] signatureBytes = signer.ReadOctetString();
    using var publicKey = embeddedCertificate.GetRSAPublicKey() ?? throw new Exception("CMS signer certificate has no RSA key.");
    Assert(publicKey.VerifyData(setWriter.Encode(), signatureBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
        "CMS signature does not verify over the DER SET OF signed attributes.");
}

static byte[] BuildPdf(string flavor)
{
    var objects = new List<string>
    {
        flavor switch
        {
            "direct-acroform" => "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /SigFlags 0 >> >>",
            "indirect-fields" => "<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R >>",
            _ => "<< /Type /Catalog /Pages 2 0 R >>",
        },
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>",
    };
    if (flavor == "indirect-fields")
    {
        objects.Add("<< /Fields 5 0 R /SigFlags 0 >>");
        objects.Add("[6 0 R]");
        objects.Add("<< /FT /Tx /T (ExistingField) >>");
    }
    var output = new StringBuilder("%PDF-1.7\n");
    var offsets = new List<int> { 0 };
    for (int i = 0; i < objects.Count; i++)
    {
        offsets.Add(Encoding.Latin1.GetByteCount(output.ToString()));
        output.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
    }
    int xrefOffset = Encoding.Latin1.GetByteCount(output.ToString());
    output.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
    foreach (int offset in offsets.Skip(1)) output.Append($"{offset:D10} 00000 n \n");
    output.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
    return Encoding.Latin1.GetBytes(output.ToString());
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
