// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>What a page asks for when it is shown in a presentation.</summary>
public sealed class PagePresentationTests
{
    /// <summary>The seconds a wipe takes.</summary>
    private const double WipeSeconds = 2;

    /// <summary>The seconds the wipe page stays.</summary>
    private const double WipeStay = 5;

    /// <summary>The seconds a split takes.</summary>
    private const double SplitSeconds = 0.5;

    /// <summary>The seconds the plain page stays.</summary>
    private const double PlainStay = 7;

    /// <summary>The direction of the wipe, in degrees.</summary>
    private const int WipeDirection = 90;

    /// <summary>The page with a wipe and a stay time.</summary>
    private const int WipePage = 0;

    /// <summary>The page with a vertical outward split.</summary>
    private const int SplitPage = 1;

    /// <summary>The page that asks only to advance by itself.</summary>
    private const int PlainPage = 2;

    /// <summary>The page that asks for nothing.</summary>
    private const int BarePage = 3;

    /// <summary>The page whose transition is not a dictionary.</summary>
    private const int DamagedPage = 4;

    /// <summary>Gets a document with one page of each kind.</summary>
    private static byte[] Slides => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R 6 0 R 7 0 R] /Count 5 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Dur 5 /Trans << /Type /Trans /S /Wipe /D 2 /Di 90 >> >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Trans << /S /Split /D 0.5 /Dm /V /M /O >> >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Dur 7 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Trans 12 >>");

    /// <summary>Each page gives its transition and stay time, a page that only stays gives a replace, and a bare page gives nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReadsWhatEachPageAsksFor()
    {
        using var document = PdfDocumentReader.Open(Slides, null);

        var wipe = PdfDocumentViewerPreferences.GetPresentation(document, WipePage);
        var split = PdfDocumentViewerPreferences.GetPresentation(document, SplitPage);
        var plain = PdfDocumentViewerPreferences.GetPresentation(document, PlainPage);

        await Assert.That(wipe).IsNotNull();
        await Assert.That(wipe!.StyleKind).IsEqualTo(PdfTransitionStyle.Wipe);
        await Assert.That(wipe.Duration).IsEqualTo(WipeSeconds);
        await Assert.That(wipe.Direction).IsEqualTo(WipeDirection);
        await Assert.That(wipe.AdvanceAfter).IsEqualTo(WipeStay);
        await Assert.That(split!.StyleKind).IsEqualTo(PdfTransitionStyle.Split);
        await Assert.That(split.Duration).IsEqualTo(SplitSeconds);
        await Assert.That(split.IsVertical).IsTrue();
        await Assert.That(split.IsInward).IsFalse();
        await Assert.That(split.AdvanceAfter).IsNull();
        await Assert.That(plain!.StyleKind).IsEqualTo(PdfTransitionStyle.Replace);
        await Assert.That(plain.Duration).IsEqualTo(0);
        await Assert.That(plain.AdvanceAfter).IsEqualTo(PlainStay);
        await Assert.That(PdfDocumentViewerPreferences.GetPresentation(document, BarePage)).IsNull();
    }

    /// <summary>A page number outside the document and a damaged transition both give nothing instead of failing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OutOfRangeAndDamagedPagesGiveNothing()
    {
        using var document = PdfDocumentReader.Open(Slides, null);

        await Assert.That(PdfDocumentViewerPreferences.GetPresentation(document, -1)).IsNull();
        await Assert.That(PdfDocumentViewerPreferences.GetPresentation(document, document.PageCount)).IsNull();
        await Assert.That(PdfDocumentViewerPreferences.GetPresentation(document, DamagedPage)).IsNull();
    }

    /// <summary>A style name the library does not know reads as a replace, and every known name reads as its own style.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task StyleNamesReadAsTheirStyles()
    {
        var names = new[] { "Split", "Blinds", "Box", "Wipe", "Dissolve", "Glitter", "Fly", "Push", "Cover", "Uncover", "Fade", "R", "Nonsense" };
        var styles = new[]
        {
            PdfTransitionStyle.Split,
            PdfTransitionStyle.Blinds,
            PdfTransitionStyle.Box,
            PdfTransitionStyle.Wipe,
            PdfTransitionStyle.Dissolve,
            PdfTransitionStyle.Glitter,
            PdfTransitionStyle.Fly,
            PdfTransitionStyle.Push,
            PdfTransitionStyle.Cover,
            PdfTransitionStyle.Uncover,
            PdfTransitionStyle.Fade,
            PdfTransitionStyle.Replace,
            PdfTransitionStyle.Replace,
        };

        for (var i = 0; i < names.Length; i++)
        {
            var transition = new PdfPageTransition(names[i], 1, "H", "I", 0, 1, false, null);
            await Assert.That(transition.StyleKind).IsEqualTo(styles[i]);
        }
    }
}
