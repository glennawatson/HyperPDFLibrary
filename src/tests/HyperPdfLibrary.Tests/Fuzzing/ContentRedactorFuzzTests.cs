// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks redaction policies against the geometry and state of individual content objects.</summary>
public sealed class ContentRedactorFuzzTests
{
    /// <summary>The number of generated object configurations.</summary>
    private const int Samples = 96;

    /// <summary>The invisible text rendering mode.</summary>
    private const int Invisible = 3;

    /// <summary>An area beyond the unit square.</summary>
    private static readonly PdfRectangle Away = new(3, 3, 4, 4);

    /// <summary>The bounds assigned to an image or glyph.</summary>
    private static readonly PdfRectangle Unit = new(0, 0, 1, 1);

    /// <summary>A shading without finite bounds cannot be wholly covered by a finite redaction.</summary>
    [Test]
    public void WholeCoverageRequiresFiniteBounds() =>
        Gen.Byte.Sample(
            static extent =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                var shading = new PdfShadingObject { OriginalBounds = PdfPageObject.Unbounded };
                content.ObjectItems.Add(shading);
                var tally = new RedactionTally();
                new ContentRedactor([new(-extent, -extent, extent, extent)], PdfRedactionOptions.Default, tally, budget.Token).Redact(content);
                return !shading.IsDeleted && tally.PathsRemoved == 0;
            },
            iter: Samples);

    /// <summary>Opaque or deliberately retained invisible text stays, and mark properties are scrubbed only when a glyph is removed.</summary>
    [Test]
    public void TextPolicyScrubsOnlyAffectedMarks() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (opaque, invisible, removeInvisible, code) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                var actual = new PdfDictionary(document.Objects);
                actual.Set(KnownName.ActualText, PdfValue.FromInteger(code));
                var alternate = new PdfDictionary(document.Objects);
                alternate.Set(KnownName.Alt, PdfValue.FromInteger(code));
                PdfMark[] marks = [new(default, null, default), new(default, new(document.Objects), default), new(default, actual, default), new(default, alternate, default)];
                var text = new PdfTextObject { OriginalBounds = Unit, IsOpaque = opaque, RenderMode = invisible ? Invisible : 0, Marks = marks };
                text.SetGlyphs([new(code, 0, 1, 0, 1, 0, 1, default, Unit)]);
                content.ObjectItems.Add(text);
                var tally = new RedactionTally();
                new ContentRedactor([Away, Unit], PdfRedactionOptions.Default with { RemoveInvisibleText = removeInvisible }, tally, budget.Token).Redact(content);
                var removed = !opaque && (!invisible || removeInvisible);
                return tally.GlyphsRemoved == (removed ? 1 : 0) && text.IsGlyphRemoved(0) == removed
                    && Array.TrueForAll(marks, mark => mark.IsScrubbed == (removed && mark.Properties is { Count: > 0 }));
            },
            iter: Samples);

    /// <summary>Clipping controls touched line art but not whole-object containment. Flat paths still count as touched.</summary>
    [Test]
    public void LineArtModesUseClippedOrFullBounds() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<PdfRedactionLineArtMode>())),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (mode, flat, clipped, vertical, distant) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                PdfPageObject item = vertical ? new PdfPathObject() : new PdfShadingObject();
                item.OriginalBounds = new(0, 0, flat && vertical ? 0 : 1, flat && !vertical ? 0 : 1);
                item.ClipBounds = Unit;
                if (clipped)
                {
                    item.ClipBounds = vertical ? new(0, Away.Bottom, 1, Away.Top) : Away;
                }

                content.ObjectItems.Add(item);
                var tally = new RedactionTally();
                new ContentRedactor([distant ? Away : Unit], PdfRedactionOptions.Default with { LineArt = mode }, tally, budget.Token).Redact(content);
                var expected = !distant && (mode == PdfRedactionLineArtMode.RemoveCovered || (mode == PdfRedactionLineArtMode.RemoveTouched && !clipped));
                return item.IsDeleted == expected && tally.PathsRemoved == (expected ? 1 : 0);
            },
            iter: Samples);

    /// <summary>Image modes distinguish touching the bounding box, painting inside the clip and blanking a pixel centre.</summary>
    [Test]
    public void ImageModesReportDeletionOrPixelBlanking() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<PdfRedactionImageMode>())),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(
            static (mode, distant, clipped, damaged, pixel) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                var original = new PdfImageObject { Dictionary = new(document.Objects) };
                original.SetPixels(1, 1, PdfImagePixelFormat.Gray8, [pixel]);
                var image = new PdfImageObject { OriginalBounds = Unit, ClipBounds = clipped ? Away : Unit, Dictionary = original.Dictionary, Stream = damaged ? null : original.Replacement };
                content.ObjectItems.Add(image);
                var tally = new RedactionTally();
                new ContentRedactor([distant ? Away : Unit], PdfRedactionOptions.Default with { Images = mode }, tally, budget.Token).Redact(content);
                var blank = !distant && !damaged && mode == PdfRedactionImageMode.BlankPixels;
                var drop = !distant && (mode == PdfRedactionImageMode.Remove || (!clipped && mode == PdfRedactionImageMode.RemoveUnlessInvisible)
                    || (damaged && mode == PdfRedactionImageMode.BlankPixels));
                return image.IsDeleted == drop && tally.ImagesRemoved == (drop ? 1 : 0) && tally.ImagesBlanked == (blank ? 1 : 0);
            },
            iter: Samples);

    /// <summary>Forms are opened only if their bounds might overlap, and counted only when their own drawing changes.</summary>
    [Test]
    public void RewritesOnlyFormsWithChangedChildren() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (bounded, distant, paint) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                var form = new PdfFormObject
                {
                    Owner = content,
                    BoundingBox = bounded ? Unit : null,
                    OriginalBounds = Unit,
                    Stream = new(new(document.Objects), paint ? "0 0 1 1 re f"u8.ToArray() : []),
                };
                content.ObjectItems.Add(form);
                var tally = new RedactionTally();
                var options = PdfRedactionOptions.Default with { LineArt = PdfRedactionLineArtMode.RemoveCovered };
                new ContentRedactor([distant ? Away : Unit], options, tally, budget.Token).Redact(content);
                return (form.ReadContent is null) == (distant && bounded) && tally.FormsRewritten == (!distant && paint ? 1 : 0) && tally.PathsRemoved == tally.FormsRewritten;
            },
            iter: Samples);
}
