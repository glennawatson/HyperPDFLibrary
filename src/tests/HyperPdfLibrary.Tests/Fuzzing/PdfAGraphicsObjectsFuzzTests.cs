// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the independent transparency and device settings of a named graphics object.</summary>
public sealed class PdfAGraphicsObjectsFuzzTests
{
    /// <summary>The PDF/A-1 check expects one compatible name. Later editions check the first name in an array except in PDF 2.0, where the array is retained.</summary>
    [Test]
    public void BlendNamesAndOpacityHaveSeparateFindings() =>
        Gen.Select(Gen.OneOf("/Normal", "/Compatible", "/Multiply", "/Unknown", "[0 /Unknown /Normal]", "[false]", string.Empty), Gen.Bool, Gen.OneOf("1", "false", "0.5"), Gen.Bool)
            .Sample(static (blend, modern, alpha, defined) =>
            {
                var entries = defined ? $"/CA {alpha} /ca {alpha} /SMask << >> /TR2 /Custom /HTO 1 /HTP 0 /TR /Identity" : "/TR2 /Default /SMask /None";
                using var doc = StructureDocuments.Open($"{entries} {(blend.Length == 0 ? string.Empty : $"/BM {blend}")}");
                using var budget = FuzzInputs.Budget();
                var walk = new PdfAGraphicsWalk(new(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA1B, budget.Token));
                PdfAGraphicsObjects.CheckExtGState(walk, doc.Catalog, "state");
                PdfAGraphicsObjects.CheckExtGState(walk, doc.Catalog, "duplicate");
                var count = defined && alpha != "1" ? 1 : 0;
                var bad = blend == "/Unknown" || (!modern && blend.StartsWith("[0", StringComparison.Ordinal));
                return (walk.Context.FailureOf(PdfARule.ExtGStateStrokeAlpha)?.Count ?? 0) == count && (walk.Context.FailureOf(PdfARule.ExtGStateFillAlpha)?.Count ?? 0) == count
                    && (walk.Context.FailureOf(PdfARule.BlendModeName) is not null) == bad && (walk.Context.FailureOf(PdfARule.ExtGStateTransfer2) is not null) == defined
                    && (walk.Context.FailureOf(PdfARule.ExtGStateBlendModePdfA1) is null) == (blend.Length == 0 || blend is "/Normal" or "/Compatible");
            });

    /// <summary>A PostScript XObject is checked even without data. A form can fail the PostScript, OPI and group rules independently.</summary>
    [Test]
    public void FormAndPostScriptDictionaryRulesDoNotNeedAStream() =>
        Gen.Select(Gen.OneOf("PS", "Other", "Form"), Gen.OneOf("/PS true", "/Subtype2 /PS", string.Empty), Gen.Bool, Gen.Bool).Sample(static (type, fragment, opi, group) =>
        {
            using var doc = StructureDocuments.Open($"/Subtype /{type} {fragment} {(opi ? "/OPI false /Ref << >>" : string.Empty)} /Group {(group ? "<< /S /Transparency >>" : "false")}");
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA1B, budget.Token));
            var state = new PdfAContentState(default, PdfAGraphicsSnapshot.Initial, "form");
            var value = PdfValue.FromDictionary(doc.Catalog);
            PdfAContentNested.UseXObject(walk, state, value);
            PdfAContentNested.UseXObject(walk, state, value);
            return (walk.Context.FailureOf(PdfARule.XObjectPostScript)?.Count ?? 0) == (type == "PS" ? 1 : 0)
                && (walk.Context.FailureOf(PdfARule.FormPostScript) is not null) == (type == "Form" && (opi || fragment.Length != 0))
                && (walk.Context.FailureOf(PdfARule.TransparencyGroupPdfA1) is not null) == (type == "Form" && group);
        });
}
