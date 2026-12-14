// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the PDF/A signature rules independently of signature validity or a trusted certificate store.</summary>
public sealed class PdfASignatureRulesFuzzTests
{
    /// <summary>A permission not defined by PDF/A.</summary>
    private const string UnknownKey = "/Unknown true";

    /// <summary>Cycles in a field's kids or inherited type do not create a signature or an unbounded walk.</summary>
    [Test]
    public void CircularFieldReferencesStopAtTheFieldLimit() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (kids, parent) =>
        {
            var edges = $"{(kids ? "/Kids [4 0 R]" : string.Empty)} {(parent ? "/Parent 4 0 R" : string.Empty)}";
            using var doc = StructureDocuments.Open("/AcroForm << /Fields [4 0 R] >>", $"<< /T (field) /V << >> {edges} >>");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfASignatureRules.Check(scan, new());
            return scan.Context.FailureOf(PdfARule.SignatureByteRange) is null;
        });

    /// <summary>Permission keys are edition specific. Digest entries in a signature reference matter only when DocMDP is present.</summary>
    [Test]
    public void PermissionAndDigestKeysHaveSeparateRules() =>
        Gen.Select(
            Gen.Bool,
            Gen.OneOf(string.Empty, "/UR3 true", UnknownKey, "/Unknown null"),
            Gen.Bool,
            Gen.OneOf(string.Empty, "/DigestLocation [0]", "/DigestMethod /SHA256", "/DigestValue (value)")).Sample(static (docMdp, extra, inherited, digest) =>
        {
            var permission = $"/Perms << {(docMdp ? "/DocMDP 6 0 R" : string.Empty)} {extra} >>";
            using var doc = StructureDocuments.Open(
                $"{permission} /AcroForm << /Fields [null 4 0 R] >>",
                $"<< /FT /{(inherited ? "Sig" : "Tx")} /Kids [null << >> 5 0 R] >>",
                "<< /Parent 4 0 R /T (child) /V 6 0 R >>",
                $"<< /Reference [true << {digest} >>] /Contents <00> >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            using var scan = new PdfAFileScan(context);
            PdfASignatureRules.Check(scan, new());
            return (context.FailureOf(PdfARule.Permissions) is not null) == (extra == UnknownKey)
                && (context.FailureOf(PdfARule.PermissionsPdfA4) is not null) == (extra is "/UR3 true" or UnknownKey)
                && (context.FailureOf(PdfARule.SignatureReferenceDigest) is not null) == (inherited && docMdp && digest.Length > 0)
                && (context.FailureOf(PdfARule.SignatureByteRange) is not null) == inherited && (context.FailureOf(PdfARule.SignatureSignerCount) is not null) == inherited;
        });

    /// <summary>A genuine signed container supplies one signer and its certificate even with trailing padding. A truncated container supplies neither.</summary>
    [Test]
    public void CmsPaddingDoesNotHideSigners()
    {
        using var certificate = TestSignedPdf.CreateCertificate(TimeProvider.System);
        var cms = PdfSigning.CreateCms("signed"u8.ToArray(), certificate);
        Gen.Select(Gen.Byte, Gen.Bool).Sample((padding, intact) =>
        {
            var length = intact ? cms.Length : 1;
            var contents = new byte[length + padding];
            cms.AsSpan(0, length).CopyTo(contents);
            using var doc = StructureDocuments.Open("/AcroForm << /Fields [4 0 R] >>", $"<< /FT /Sig /V << /Contents <{Convert.ToHexString(contents)}> >> >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4, budget.Token);
            using var scan = new PdfAFileScan(context);
            PdfASignatureRules.Check(scan, new());
            return (context.FailureOf(PdfARule.SignatureSignerCount) is null) == intact && (context.FailureOf(PdfARule.SignatureCertificate) is null) == intact;
        });
    }
}
