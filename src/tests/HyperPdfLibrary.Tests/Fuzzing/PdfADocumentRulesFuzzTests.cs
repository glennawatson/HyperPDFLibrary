// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/A document metadata and version entries before and after conversion.</summary>
public sealed class PdfADocumentRulesFuzzTests
{
    /// <summary>The PDF null object.</summary>
    private const string Missing = "null";

    /// <summary>Only ModDate belongs alone in a PDF/A-4 information dictionary. A catalog version, when present, must be a 2.x name.</summary>
    [Test]
    public void CatalogVersionAndInfoAreCheckedIndependently() =>
        Gen.Select(Gen.OneOf(Missing, "/1.7", "/2", "/2-0", "/2.x", "/2.9"), Gen.OneOf(Missing, "false", "<< /ModDate (D:2024) >>", "<< /Title (T) >>", "<< >>"), Gen.Bool, Gen.Enum<PdfALevel>())
            .Sample(static (version, info, piece, level) =>
            {
                using var doc = StructureDocuments.Open($"/Version {version} /K {info} {(piece ? "/PieceInfo << >>" : string.Empty)}");
                doc.Objects.Trailer.Set(KnownName.Info, doc.Catalog.GetRaw(KnownName.K));
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, level, budget.Token);
                PdfADocumentRules.Check(context);
                var session = new PdfAConversionSession(doc, level, [], budget.Token);
                PdfAConversionVersion.Apply(session);
                return (context.FailureOf(PdfARule.VersionPdf20) is null) == (version is Missing or "/2.9")
                    && (context.FailureOf(PdfARule.InfoNeedsPieceInfo) is null) == (piece || info == Missing)
                    && (context.FailureOf(PdfARule.InfoOnlyModDate) is null) == (info is Missing or "false" || info.Contains("/ModDate", StringComparison.Ordinal))
                    && !doc.Objects.Catalog.ContainsKey(KnownName.Version) && doc.Objects.Version == PdfAConversionVersion.Of(session.Part);
            });
}
