// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the catalog entries made for a signature's algorithms, format and validation data.</summary>
public sealed class PdfSigningDeclarationsFuzzTests
{
    /// <summary>ISO extension levels for additional hashes and elliptic curves.</summary>
    private const int HashLevel = 32_001;

    /// <summary>The level for the digital signature extension.</summary>
    private const int CurveLevel = 32_002;

    /// <summary>The ESIC extension level for CAdES.</summary>
    private const int CadesLevel = 2;

    /// <summary>Raising to PDF 2.0 avoids redundant ESIC entries, and redeclaring the same signature is idempotent.</summary>
    [Test]
    public void OnlyNecessaryExtensionsAreDeclared() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(PdfSignatureFormat.Pkcs7Detached, PdfSignatureFormat.CadesDetached, PdfSignatureFormat.Rfc3161))
            .Sample(static (alreadyModern, sha3, ec, validation, format) =>
            {
                var catalog = alreadyModern ? "<< /Type /Catalog /Version /2.0 /Pages 2 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>";
                using var document = PdfDocumentReader.Open(MiniPdf.Build(catalog, "<< /Type /Pages /Count 0 /Kids [] >>"), null);
                using var transaction = StoreTransactions.BeginTransaction(document.Objects, "Sign");
                var digest = sha3 ? PdfDigestMethod.Sha3_256 : PdfDigestMethod.Sha256;
                PdfSigningDeclarations.DeclareFor(document, format, digest, ec, validation);
                var original = document.Objects.Catalog;
                PdfSigningDeclarations.DeclareFor(document, format, digest, ec, validation);
                var extensions = PdfDocumentExtensionDeclarations.GetDeveloperExtensions(document);
                var iso = extensions.Where(static e => e.Prefix == "ISO_").Select(static e => e.ExtensionLevel).ToArray();
                var esic = PdfDocumentExtensionEditing.GetExtensionLevel(document, "ESIC");
                var validationLevel = validation || format == PdfSignatureFormat.Rfc3161 ? 1 : 0;
                var level = format == PdfSignatureFormat.CadesDetached ? CadesLevel : validationLevel;
                var same = ReferenceEquals(original, document.Objects.Catalog);
                transaction.Rollback();
                return same && iso.Length == (ec ? 1 : 0) + (sha3 ? 1 : 0) && iso.Contains(HashLevel) == sha3 && iso.Contains(CurveLevel) == ec
                    && esic == (alreadyModern || sha3 || ec ? 0 : level) && PdfDocumentExtensionDeclarations.GetDeveloperExtensions(document).Length == 0;
            });
}
