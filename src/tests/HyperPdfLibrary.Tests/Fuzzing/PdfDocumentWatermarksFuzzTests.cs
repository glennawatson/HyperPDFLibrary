// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the resources, placement and edit history of watermarks on generated pages.</summary>
public sealed class PdfDocumentWatermarksFuzzTests
{
    /// <summary>The width of the partially opaque range used in the properties.</summary>
    private const float HalfOpacity = 0.5F;

    /// <summary>The font resource of the flat test document.</summary>
    private const int FlatFont = 3;

    /// <summary>The text drawn by the editable watermark.</summary>
    private const string Review = "Review";

    /// <summary>The text attempted on the archival sample.</summary>
    private const string Draft = "Draft";

    /// <summary>Image watermarks keep the pixel channels, alpha mask and stacking order.</summary>
    /// <returns>The generated watermark edits.</returns>
    [Test]
    public Task ImageKeepsColorAndTransparency() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.OneOf(Enum.GetValues<PdfWatermarkAnchor>())).SampleAsync(static async (channel, opaque, behind, anchor) =>
        {
            using var budget = FuzzInputs.Budget();
            using var document = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(1), null);
            byte[] pixels = [channel, 0, 1, opaque ? byte.MaxValue : (byte)0];
            var image = new PdfWatermarkBitmap(pixels, 1, 1, channel + 1);
            var options = PdfWatermarkOptions.Default with { Anchor = anchor, Behind = behind, Margin = channel, RotationDegrees = channel, Opacity = behind ? HalfOpacity : 1 };
            int[] pages = [0, 0];
            if (opaque)
            {
                PdfDocumentWatermarks.AddImage(document, pages, image, options);
            }
            else
            {
                await PdfDocumentWatermarks.AddImageAsync(document, pages, image, options, budget.Token);
            }

            var form = OverlayTests.FormOf(document, 0);
            var stream = form.Dictionary.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.XObject)!.GetStream(document.Objects.Names.Intern("WmImage"u8))!;
            await Assert.That(stream.Dictionary.ContainsKey(KnownName.SMask)).IsEqualTo(!opaque);
            await Assert.That(stream.DecodeToArray()).IsEquivalentTo(new byte[] { 1, 0, channel });
            var streams = OverlayTests.Streams(document, 0);
            await Assert.That(streams.Count(static s => s.Contains(" Do", StringComparison.Ordinal))).IsEqualTo(1);
            await Assert.That(streams[behind ? 0 : streams.Length - 1]).Contains(" Do");
        });

    /// <summary>Font selection remains local to the watermark form, including when a document font is reused.</summary>
    /// <returns>The generated edits.</returns>
    [Test]
    public Task TextUsesTheSelectedFont() =>
        Gen.Select(Gen.Byte, Gen.OneOf(Enum.GetValues<AppearanceFont>()), Gen.Bool).SampleAsync(static async (channel, face, reuse) =>
        {
            using var budget = FuzzInputs.Budget();
            using var document = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(1), null);
            var style = new PdfTextWatermarkStyle { Red = (float)channel / byte.MaxValue, Green = 1, Blue = 0, Font = face, DocumentFont = reuse ? new(FlatFont, 0) : default, FontSize = channel + 1 };
            var options = PdfWatermarkOptions.Default with { LayerName = reuse ? Review : null };
            int[] pages = [0];
            if (reuse)
            {
                await PdfDocumentWatermarks.AddTextAsync(document, pages, Review, style, options, budget.Token);
            }
            else
            {
                PdfDocumentWatermarks.AddText(document, pages, Review, style, options);
            }

            var form = OverlayTests.FormOf(document, 0);
            var fonts = form.Dictionary.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.Font)!;
            var id = fonts.GetRaw(document.Objects.Names.Intern("WmFont"u8)).AsReference();
            await Assert.That(id.IsValid).IsTrue();
            await Assert.That(id == style.DocumentFont).IsEqualTo(reuse);
            await Assert.That(form.Dictionary.ContainsKey(KnownName.OC)).IsEqualTo(reuse);
            await Assert.That(PdfDocumentEditing.Undo(document)).IsTrue();
        });

    /// <summary>Values that cannot be written as PDF numbers or encoded as text must not leave an edit.</summary>
    [Test]
    public void UnwritableTextAndNumbersAreRefused() =>
        Gen.Select(Gen.OneOf(float.NaN, float.PositiveInfinity, float.NegativeInfinity), Gen.Byte).Sample(static (invalid, width) =>
        {
            using var document = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(1), null);
            var options = PdfWatermarkOptions.Default;
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfWatermarkForms.ValidateStyle(new() { FontSize = invalid }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfWatermarkForms.ValidateStyle(new() { Green = invalid }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfWatermarkForms.ValidateOptions(options with { RotationDegrees = invalid }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfWatermarkForms.ValidateOptions(options with { Margin = invalid }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfWatermarkForms.ValidateOptions(options with { Opacity = invalid }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfWatermarkImage.Create(new(ReadOnlyMemory<byte>.Empty, 1, 1, invalid)));
            _ = Assert.Throws<ArgumentException>(() => PdfWatermarkImage.Create(new(ReadOnlyMemory<byte>.Empty, 1, 1, width + 1)));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentWatermarks.AddText(document, [0], "中", new(), options));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentWatermarks.AddText(document, [0], "中", new() { DocumentFont = new(FlatFont, 0) }, options));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentWatermarks.AddText(document, [0], "x", new() { DocumentFont = new(int.MaxValue - width, 0) }, options));
            return !StoreEditing.HasEdits(document.Objects);
        });

    /// <summary>A font reference alone does not satisfy the PDF/A requirement for an embedded font.</summary>
    [Test]
    public void ArchivalClaimsForbidUnembeddedFonts() =>
        Gen.Bool.Sample(static archival =>
        {
            var pdf = ConformancePdf.Page();
            var number = pdf.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            ConformancePdf.Claim(pdf, archival ? 1 : null, archival ? "B" : null, null);
            using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var style = new PdfTextWatermarkStyle { DocumentFont = new(number, 0) };
            if (!archival)
            {
                PdfDocumentWatermarks.AddText(document, [0], Draft, style, PdfWatermarkOptions.Default);
                return OverlayTests.FormOf(document, 0).Dictionary.IsName(KnownName.Subtype, KnownName.Form);
            }

            _ = Assert.Throws<InvalidOperationException>(() => PdfDocumentWatermarks.AddText(document, [0], Draft, style, PdfWatermarkOptions.Default));
            _ = Assert.Throws<InvalidOperationException>(() => PdfDocumentWatermarks.AddText(document, [0], Draft, new(), PdfWatermarkOptions.Default));
            _ = Assert.Throws<InvalidOperationException>(() => PdfDocumentWatermarks.AddText(document, [0], Draft, style, new() { LayerName = Draft }));
            _ = Assert.Throws<InvalidOperationException>(() => PdfDocumentWatermarks.AddText(document, [0], Draft, style, new() { Opacity = HalfOpacity }));
            return !StoreEditing.HasEdits(document.Objects);
        });
}
