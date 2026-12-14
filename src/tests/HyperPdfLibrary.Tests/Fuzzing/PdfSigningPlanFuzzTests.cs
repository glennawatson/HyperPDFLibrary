// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Previews signatures over generated documents, options and signers.</summary>
public sealed class PdfSigningPlanFuzzTests
{
    /// <summary>The number of generated plans.</summary>
    private const int Samples = 1500;

    /// <summary>The size of the RSA key of the certificate without a common name.</summary>
    private const int KeyBits = 2048;

    /// <summary>The fully opaque alpha value.</summary>
    private const byte Opaque = 255;

    /// <summary>The second part of PDF/A.</summary>
    private const int SecondPart = 2;

    /// <summary>The name of the existing field.</summary>
    private const string Field = "Approval";

    /// <summary>A field name the documents do not have.</summary>
    private const string Missing = "Missing";

    /// <summary>A new field name that is not allowed.</summary>
    private const string Dotted = "A.B";

    /// <summary>A reference to the field object.</summary>
    private const string FieldReference = "4 0 R";

    /// <summary>The side of a visible signature.</summary>
    private const int Side = 10;

    /// <summary>The page tree of the generated files.</summary>
    private const string PageTree = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";

    /// <summary>The page of the generated files.</summary>
    private const string PageObject = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] >>";

    /// <summary>A certificate whose subject has no common name.</summary>
    private static readonly byte[] Nameless = CreateNameless();

    /// <summary>A file whose field has been signed.</summary>
    private static readonly byte[] SignedForm = SigningFixtures.Sign(SigningFixtures.WithEmptyField(string.Empty), SignatureFixtures.Signer, new() { FieldName = Field });

    /// <summary>The documents signatures are planned over.</summary>
    private enum Kind
    {
        /// <summary>No signature field.</summary>
        Blank = 0,

        /// <summary>An empty signature field.</summary>
        EmptyField = 1,

        /// <summary>A field written inside the form, with no rectangle.</summary>
        DirectField = 2,

        /// <summary>A field that requires the document to be locked.</summary>
        RequiresLock = 3,

        /// <summary>A field that does not allow the document to be locked.</summary>
        ForbidsLock = 4,

        /// <summary>A PDF/A-1 claim.</summary>
        PdfA1 = 5,

        /// <summary>A PDF/A-2 claim.</summary>
        PdfA2 = 6,

        /// <summary>A PDF/UA claim.</summary>
        PdfUa = 7,

        /// <summary>A field that asks for a timestamp.</summary>
        Timestamped = 8,

        /// <summary>A field that is already signed.</summary>
        Signed = 9,

        /// <summary>A file of PDF 2.0.</summary>
        Pdf20 = 10,
    }

    /// <summary>The signer a plan is made for.</summary>
    private enum Signer
    {
        /// <summary>No signer yet.</summary>
        None = 0,

        /// <summary>A signer with no certificate.</summary>
        Empty = 1,

        /// <summary>A certificate with a common name.</summary>
        Named = 2,

        /// <summary>A certificate without a common name.</summary>
        Nameless = 3,
    }

    /// <summary>Every plan reports a problem exactly when the document or options cannot be signed as asked.</summary>
    [Test]
    public void GeneratedPlansReportWhatCannotBeDone()
    {
        var fields = Gen.OneOf(Gen.Const((string?)null), Gen.Const((string?)Field), Gen.Const((string?)Missing));
        var names = Gen.OneOf(Gen.Const((string?)null), Gen.Const((string?)string.Empty), Gen.Const((string?)"New"), Gen.Const((string?)Dotted), Gen.Const((string?)Field));
        var locks = Gen.OneOf(Gen.Const((bool?)null), Gen.Const((bool?)true), Gen.Const((bool?)false));
        var signerName = Gen.OneOf(Gen.Const((string?)null), Gen.Const((string?)"Someone"));
        var look = Gen.Select(Gen.Int[0, 1], Gen.Bool, Gen.Bool, Gen.Bool, static (page, visible, picture, opaque) => new Look(page, visible, picture, opaque));
        var choice = Gen.Select(fields, names, locks, signerName, look, static (field, name, locked, signed, seen) => new Choice(field, name, locked, signed, seen));
        var digest = Gen.OneOf(Gen.Const((PdfDigestMethod?)null), Gen.Const((PdfDigestMethod?)PdfDigestMethod.Sha3_256), Gen.Const((PdfDigestMethod?)PdfDigestMethod.Sha384));
        var format = Gen.OneOf(Gen.Const((PdfSignatureFormat?)null), Gen.Const((PdfSignatureFormat?)PdfSignatureFormat.CadesDetached));
        var dated = Gen.Select(digest, format, Gen.Bool, static (method, encoding, stated) => new Encoding(method, encoding, stated));
        Gen.Select(Gen.Enum<Kind>(), choice, dated, Gen.Enum<Signer>(), Gen.Enum<PdfMdpPermission>()).Sample(Plans, iter: Samples);
    }

    /// <summary>Previews one signature.</summary>
    /// <param name="kind">The document.</param>
    /// <param name="choice">The options.</param>
    /// <param name="encoding">How the signature is encoded and dated.</param>
    /// <param name="signer">The signer.</param>
    /// <param name="certification">The certification asked for.</param>
    /// <returns><see langword="true"/> when the preview is consistent.</returns>
    private static bool Plans(Kind kind, Choice choice, Encoding encoding, Signer signer, PdfMdpPermission certification)
    {
        using var document = PdfDocumentReader.Open(Build(kind), null);
        var options = Options(choice, certification) with
        {
            Digest = encoding.Digest,
            Format = encoding.Format,
            SigningTime = encoding.Stated ? DateTimeOffset.UnixEpoch : null,
            Clock = encoding.Stated ? TimeProvider.System : null,
            Location = choice.SignerName,
        };
        var preview = PdfDocumentSigning.Preview(document, options, Identity(signer));
        var mustRefuse = signer == Signer.Empty || choice.Field == Missing || (choice.Field is null && choice.NewName == Dotted);
        return preview.CanSign == (preview.Problems.Count == 0) && preview.LaterChanges.Length > 0 && !(mustRefuse && preview.CanSign);
    }

    /// <summary>Gets the signing options.</summary>
    /// <param name="choice">The generated options.</param>
    /// <param name="certification">The certification asked for.</param>
    /// <returns>The options.</returns>
    private static PdfSigningOptions Options(Choice choice, PdfMdpPermission certification)
    {
        var pixels = new byte[] { 0, 0, 0, choice.Look.Opaque ? Opaque : (byte)0 };
        var appearance = new PdfSignatureAppearance
        {
            PageIndex = choice.Look.Page,
            Rectangle = choice.Look.Visible ? new(1, 1, Side, Side) : default,
            Image = choice.Look.Picture ? new PdfWatermarkBitmap(pixels, 1, 1, 1) : null,
        };
        return PdfSigningOptions.Default with
        {
            FieldName = choice.Field,
            NewFieldName = choice.NewName,
            LockDocument = choice.Lock,
            SignerName = choice.SignerName,
            Certification = certification,
            Appearance = choice.Look.Page > 0 && !choice.Look.Visible ? null : appearance,
        };
    }

    /// <summary>Gets the signer's identity.</summary>
    /// <param name="signer">The kind of signer.</param>
    /// <returns>The identity.</returns>
    private static PdfSignerIdentity? Identity(Signer signer) => signer switch
    {
        Signer.Empty => new([], PdfSignatureAlgorithm.RsaPkcs1),
        Signer.Named => new([SignatureFixtures.Signer.RawData], PdfSignatureAlgorithm.RsaPkcs1),
        Signer.Nameless => new([Nameless], PdfSignatureAlgorithm.RsaPkcs1),
        _ => null,
    };

    /// <summary>Creates a certificate with no common name.</summary>
    /// <returns>The DER bytes.</returns>
    private static byte[] CreateNameless()
    {
        using var key = RSA.Create(KeyBits);
        var request = new CertificateRequest("O=Organisation", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(1));
        return certificate.RawData;
    }

    /// <summary>Builds one document.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Kind kind) => kind switch
    {
        Kind.EmptyField => Form(FieldReference, string.Empty),
        Kind.DirectField => Form($"<< /FT /Sig /T ({Field}) >>", string.Empty),
        Kind.RequiresLock => Form(FieldReference, Seed("true")),
        Kind.ForbidsLock => Form(FieldReference, Seed("false")),
        Kind.PdfA1 => Claim("pdfaid", "http://www.aiim.org/pdfa/ns/id/", 1),
        Kind.PdfA2 => Claim("pdfaid", "http://www.aiim.org/pdfa/ns/id/", SecondPart),
        Kind.PdfUa => Claim("pdfuaid", "http://www.aiim.org/pdfua/ns/id/", 1),
        Kind.Timestamped => Form(FieldReference, "/SV << /TimeStamp << /URL (http://timestamps.example.test) /Ff 1 >> >>"),
        Kind.Signed => SignedForm,
        Kind.Pdf20 => MiniPdf.Build("<< /Type /Catalog /Version /2.0 /Pages 2 0 R >>", PageTree, PageObject),
        _ => SignatureFixtures.Blank(),
    };

    /// <summary>Gets the seed values that require or forbid locking.</summary>
    /// <param name="intent">The lock intent.</param>
    /// <returns>The field entry.</returns>
    private static string Seed(string intent) => $"/SV << /Ff {PdfSeedValues.LockDocumentFlag} /LockDocument /{intent} >>";

    /// <summary>Builds a form with one field.</summary>
    /// <param name="field">The entry of the form's field list.</param>
    /// <param name="extras">Further entries of the field object.</param>
    /// <returns>The file.</returns>
    private static byte[] Form(string field, string extras) => MiniPdf.Build(
        $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{field}] >> >>",
        PageTree,
        PageObject,
        $"<< /Type /Annot /Subtype /Widget /FT /Sig /T ({Field}) /P 3 0 R {extras} >>");

    /// <summary>Builds a file whose metadata claims a standard.</summary>
    /// <param name="prefix">The namespace prefix.</param>
    /// <param name="space">The namespace.</param>
    /// <param name="part">The part claimed.</param>
    /// <returns>The file.</returns>
    private static byte[] Claim(string prefix, string space, int part)
    {
        var xmp = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
            + $"<rdf:Description rdf:about=\"\" xmlns:{prefix}=\"{space}\"><{prefix}:part>{part}</{prefix}:part></rdf:Description></rdf:RDF></x:xmpmeta>";
        return MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>",
            PageTree,
            PageObject,
            MiniPdf.Stream("/Type /Metadata /Subtype /XML", xmp));
    }

    /// <summary>How the signature is encoded and dated.</summary>
    /// <param name="Digest">The digest asked for.</param>
    /// <param name="Format">The format asked for.</param>
    /// <param name="Stated">Whether the time and clock are given.</param>
    private sealed record Encoding(PdfDigestMethod? Digest, PdfSignatureFormat? Format, bool Stated);

    /// <summary>What the signature looks like.</summary>
    /// <param name="Page">The page asked for.</param>
    /// <param name="Visible">Whether it has a rectangle.</param>
    /// <param name="Picture">Whether it has an image.</param>
    /// <param name="Opaque">Whether the image is opaque.</param>
    private sealed record Look(int Page, bool Visible, bool Picture, bool Opaque);

    /// <summary>The generated options.</summary>
    /// <param name="Field">The existing field to sign.</param>
    /// <param name="NewName">The name of a new field.</param>
    /// <param name="Lock">Whether to lock the document.</param>
    /// <param name="SignerName">The signer's name.</param>
    /// <param name="Look">The appearance.</param>
    private sealed record Choice(string? Field, string? NewName, bool? Lock, string? SignerName, Look Look);
}
