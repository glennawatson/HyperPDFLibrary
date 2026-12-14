// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the public text, image and geometry views of a marked-content page.</summary>
public sealed class PdfMarkedContentPageFuzzTests
{
    /// <summary>A character keeps its source slice and MCID. Images alone set the recognition flag, while artifacts do not count as marked characters.</summary>
    [Test]
    public void PageViewsAgreeWithTheDrawnItems() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (index, text, artifact) =>
        {
            var bounds = new PdfViewerRect(0, 0, index + 1, 1);
            var image = new PdfMarkedImage(bounds, index, artifact);
            var glyph = new PdfMarkedGlyph(bounds, index, artifact, 0, 1, 1);
            var graphics = new McidGraphics([index], [bounds]);
            var page = new PdfMarkedContentPage(index, text ? "A" : string.Empty, text ? [glyph] : [], graphics, true, new([image], [], bounds.Width, bounds.Height), default);
            var semantic = new PdfSemanticPage(index, PdfNodeOrigin.Tagged, [], page);
            return page.PageIndex == index && MathF.Abs(page.Width - bounds.Width) < float.Epsilon && MathF.Abs(page.Height - bounds.Height) < float.Epsilon
                && page.GlyphCount == (text ? 1 : 0) && page.IsImageOnly != text
                && page.MarkedCharacterCount == (text && !artifact ? 1 : 0) && page.VisibleCharacterCount == page.GlyphCount && page.HasContent(index) && page.GetBounds(index) == bounds
                && semantic.Content == page && semantic.NeedsTextRecognition != text && image.Mcid == index && image.IsArtifact == artifact && image.Bounds == bounds
                && (!text || (page.GetGlyphs(index) is [0] && page.GetText(0).SequenceEqual(page.Text.AsSpan(glyph.TextStart, glyph.TextLength))
                    && glyph.IsArtifact == artifact && glyph.Bounds == bounds));
        });
}
