// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which nested image, pattern and glyph streams contribute to page conformance.</summary>
public sealed class PdfAContentNestedFuzzTests
{
    /// <summary>The paint type that takes colour from the enclosing graphics state.</summary>
    private const int Uncoloured = 2;

    /// <summary>A direct stream inherits its caller's context, while an indirect stream reports its own object number.</summary>
    [Test]
    public void StreamContextsUseAnIndirectObjectNumberWhenAvailable() =>
        Gen.OneOf(Gen.Const((byte)0), Gen.Byte).Sample(static number =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var stream = new PdfStream(new(doc.Objects), [], 0, 0, new(number, 0), false);
            var name = PdfAContentNested.NameOf(stream, PdfAContexts.Form);
            return name == (number == 0 ? PdfAContexts.Form : PdfAContexts.Object(number));
        });

    /// <summary>The same image reached through masks and alternates is checked once, including when the alternate points back to itself.</summary>
    [Test]
    public void ImageMasksAndAlternatesShareAVisitSet() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (soft, mask, alternate) =>
        {
            var links = $"{(soft ? "/SMask 4 0 R" : string.Empty)} {(mask ? "/Mask 4 0 R" : string.Empty)}";
            var list = alternate ? "/Alternates [null << >> << /Image 4 0 R >>]" : string.Empty;
            using var doc = StructureDocuments.Open($"/K << /Subtype /Image {links} {list} >>", MiniPdf.Stream("/Subtype /Image /OPI << >> /SMask 4 0 R", string.Empty));
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA1B, budget.Token));
            var state = new PdfAContentState(default, PdfAGraphicsSnapshot.Initial, "page");
            var image = doc.Catalog.Get(KnownName.K);
            PdfAContentNested.UseXObject(walk, state, PdfValue.Null);
            PdfAContentNested.UseXObject(walk, state, image);
            PdfAContentNested.UseXObject(walk, state, image);
            return (walk.Context.FailureOf(PdfARule.XObjectOpiPdfA1)?.Count ?? 0) == (soft || mask || alternate ? 1 : 0);
        });

    /// <summary>Only tiling patterns have executable instructions. Glyph procedures may be single streams or arrays of streams.</summary>
    [Test]
    public void OnlyExecutableNestedResourcesRunOperators() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (tiling, defined, type3, local) =>
        {
            using var doc = StructureDocuments.Open(
                $"/Pattern << /T 4 0 R >> /K << /Subtype /{(type3 ? "Type3" : "Type1")} /CharProcs << /A 5 0 R /B [6 0 R null] /C false >> >>",
                MiniPdf.Stream($"/PatternType {(tiling ? PdfAColorSpaces.TilingPattern : PdfAPatterns.Shading)} /PaintType {(local ? 1 : Uncoloured)}", "badPattern"),
                MiniPdf.Stream(local ? "/Resources << >>" : string.Empty, "badGlyph"),
                MiniPdf.Stream(string.Empty, "badArray"));
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
            var graphics = PdfAGraphicsSnapshot.Initial with { Font = doc.Catalog.GetDictionary(KnownName.K) };
            var state = new PdfAContentState(new(doc.Catalog, true, false, true, null), graphics, "page");
            var found = PdfAContentNested.UsePattern(walk, state, doc.Objects.Names.Intern(defined ? "T" : "U"));
            PdfAContentNested.ShowText(walk, state);
            PdfAContentNested.ShowText(walk, state);
            var expected = (defined && tiling ? 1 : 0) + (type3 ? 1 + 1 : 0);
            return found == defined && !PdfAContentNested.UsePattern(walk, state, default) && (walk.Context.FailureOf(PdfARule.UndefinedOperator)?.Count ?? 0) == expected;
        });
}
