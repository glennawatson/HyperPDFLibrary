// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Comparison;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Comparison;

/// <summary>Checks page matching, word changes, pixel changes and metadata changes between two documents.</summary>
public sealed class PdfDocumentComparisonTests
{
    /// <summary>The side of the test pages.</summary>
    private const float Side = 200F;

    /// <summary>The size of the test text.</summary>
    private const float TextSize = 12F;

    /// <summary>The left edge of the test text.</summary>
    private const float TextLeft = 20F;

    /// <summary>The baseline of the test text.</summary>
    private const float TextTop = 150F;

    /// <summary>The place of the third page in the results.</summary>
    private const int ThirdPage = 2;

    /// <summary>The page count of the three-page documents.</summary>
    private const int ThreePages = 3;

    /// <summary>The lower left corner of the test box.</summary>
    private const float BoxStart = 20F;

    /// <summary>The side of the test box.</summary>
    private const float BoxSide = 40F;

    /// <summary>The top of the test box from the page bottom.</summary>
    private const float BoxEnd = BoxStart + BoxSide;

    /// <summary>How far a changed region may reach past the box, one comparison square.</summary>
    private const float BoxSlack = 8F;

    /// <summary>The first page's text.</summary>
    private const string Alpha = "Alpha page lists the opening terms";

    /// <summary>The second page's text.</summary>
    private const string Bravo = "Bravo page covers payment and fees";

    /// <summary>The third page's text.</summary>
    private const string Charlie = "Charlie page sets out the signatures";

    /// <summary>The side of the test image in pixels.</summary>
    private const int ImagePixels = 8;

    /// <summary>The light grey of the image before the change.</summary>
    private const byte LightGray = 220;

    /// <summary>The dark grey of the image after the change.</summary>
    private const byte DarkGray = 40;

    /// <summary>An inserted page is found and the pages after it still match.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InsertedPageLeavesLaterPagesUnchanged()
    {
        var result = await CompareAsync(Build(Alpha, Bravo), Build(Alpha, "Inserted notice about something new", Bravo));

        await Assert.That(result.Pages.Select(static p => p.Kind).ToArray()).IsEquivalentTo([PdfPageChangeKind.Unchanged, PdfPageChangeKind.Inserted, PdfPageChangeKind.Unchanged]);
        await Assert.That(result.Pages[ThirdPage].BeforeIndex).IsEqualTo(1);
        await Assert.That(result.Pages[ThirdPage].AfterIndex).IsEqualTo(ThirdPage);
    }

    /// <summary>A deleted page is found where it was.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DeletedPageIsFound()
    {
        var result = await CompareAsync(Build(Alpha, Bravo, Charlie), Build(Alpha, Charlie));

        var deleted = result.Pages.Single(static p => p.Kind == PdfPageChangeKind.Deleted);
        await Assert.That(deleted.BeforeIndex).IsEqualTo(1);
        await Assert.That(deleted.AfterIndex).IsEqualTo(-1);
        await Assert.That(result.HasPageChanges).IsTrue();
    }

    /// <summary>A page that moved is reported once as moved, not as a deletion and an insertion.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MovedPageIsPairedOnce()
    {
        var result = await CompareAsync(Build(Alpha, Bravo, Charlie), Build(Alpha, Charlie, Bravo));

        await Assert.That(result.Pages.Count).IsEqualTo(ThreePages);
        await Assert.That(result.Pages.Count(static p => p.Kind == PdfPageChangeKind.Moved)).IsEqualTo(1);
        await Assert.That(result.Pages.Any(static p => p.Kind is PdfPageChangeKind.Inserted or PdfPageChangeKind.Deleted)).IsFalse();
    }

    /// <summary>A changed word is reported as a replacement with its rectangles on both pages.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChangedWordsHaveRectanglesOnBothPages()
    {
        var result = await CompareAsync(Build("The total due is 10 dollars"), Build("The total due is 12 dollars"));

        var page = result.Pages.Single();
        var change = page.TextChanges.Single();
        await Assert.That(page.Kind).IsEqualTo(PdfPageChangeKind.Changed);
        await Assert.That(change.Kind).IsEqualTo(PdfTextChangeKind.Replaced);
        await Assert.That(change.BeforeText).IsEqualTo("10");
        await Assert.That(change.AfterText).IsEqualTo("12");
        await Assert.That(change.BeforeRects.Count).IsGreaterThan(0);
        await Assert.That(change.AfterRects.Count).IsGreaterThan(0);
        await Assert.That(change.AfterRects[0].Left).IsGreaterThan(TextLeft);
    }

    /// <summary>Graphics that differ while the text does not are found as visual changes, in the area that changed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PixelChangesWithoutTextChangesAreVisual()
    {
        using var before = OpenDrawable(BuildBoxed(1F, 0F));
        using var after = OpenDrawable(BuildBoxed(0F, 1F));
        using var same = OpenDrawable(BuildBoxed(1F, 0F));
        using var beforeRenderer = new PdfPageRenderer(before);
        using var afterRenderer = new PdfPageRenderer(after);
        using var sameRenderer = new PdfPageRenderer(same);

        var changed = (await PdfDocumentComparison.CompareAsync(before, after, new() { BeforeRenderer = beforeRenderer, AfterRenderer = afterRenderer }, CancellationToken.None)).Pages.Single();
        var unchanged = (await PdfDocumentComparison.CompareAsync(before, same, new() { BeforeRenderer = beforeRenderer, AfterRenderer = sameRenderer }, CancellationToken.None)).Pages.Single();

        await Assert.That(changed.HasTextChanges).IsFalse();
        await Assert.That(changed.HasVisualChanges).IsTrue();
        await Assert.That(changed.PixelRegions.Min(static r => r.Top)).IsGreaterThanOrEqualTo(Side - BoxEnd - BoxSlack);
        await Assert.That(unchanged.Kind).IsEqualTo(PdfPageChangeKind.Unchanged);
        await Assert.That(unchanged.ChangedPixels).IsEqualTo(0);
    }

    /// <summary>A rotation change marks the page changed though its text is the same.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RotationChangeIsReported()
    {
        var upright = new RenderTestPdf((int)Side, (int)Side) { Content = "BT /F1 12 Tf 20 150 Td (Same words) Tj ET" };
        var turned = new RenderTestPdf((int)Side, (int)Side) { Content = upright.Content, PageEntries = "/Rotate 90" };
        foreach (var pdf in new[] { upright, turned })
        {
            var font = pdf.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            pdf.Resources = $"/Font << /F1 {font} 0 R >>";
        }

        var page = (await CompareAsync(upright.ToBytes(), turned.ToBytes())).Pages.Single();

        await Assert.That(page.RotationChanged).IsTrue();
        await Assert.That(page.HasTextChanges).IsFalse();
        await Assert.That(page.Kind).IsEqualTo(PdfPageChangeKind.Changed);
    }

    /// <summary>Document information differences are listed apart from page changes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MetadataChangesAreSeparate()
    {
        var result = await CompareAsync(BuildWith(new() { Title = "Draft" }, Alpha), BuildWith(new() { Title = "Final" }, Alpha));

        var change = result.MetadataChanges.Single(static m => m.Field == nameof(PdfDocumentInfo.Title));
        await Assert.That(change.Before).IsEqualTo("Draft");
        await Assert.That(change.After).IsEqualTo("Final");
        await Assert.That(result.HasPageChanges).IsFalse();
    }

    /// <summary>An image whose pixels change while the text stays the same is a visual change inside the image's area.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChangedImagesAreVisual()
    {
        using var before = OpenDrawable(BuildPictured(LightGray));
        using var after = OpenDrawable(BuildPictured(DarkGray));
        using var beforeRenderer = new PdfPageRenderer(before);
        using var afterRenderer = new PdfPageRenderer(after);

        var page = (await PdfDocumentComparison.CompareAsync(before, after, new() { BeforeRenderer = beforeRenderer, AfterRenderer = afterRenderer }, CancellationToken.None)).Pages.Single();

        await Assert.That(page.HasTextChanges).IsFalse();
        await Assert.That(page.HasVisualChanges).IsTrue();
        await Assert.That(page.Kind).IsEqualTo(PdfPageChangeKind.Changed);
        await Assert.That(page.PixelRegions.Min(static r => r.Top)).IsGreaterThanOrEqualTo(Side - BoxEnd - BoxSlack);
        await Assert.That(page.PixelRegions.Max(static r => r.Right)).IsLessThanOrEqualTo(BoxEnd + BoxSlack);
    }

    /// <summary>
    /// A revised report with an inserted page and a changed number pairs every other page as unchanged, gives the same result
    /// each time, and leaves both documents as they were.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RevisedReportComparisonRepeatsAndLeavesInputsAlone()
    {
        using var before = OpenDrawable(Build(Alpha, "The total due is 10 dollars", Charlie));
        using var after = OpenDrawable(Build(Alpha, Bravo, "The total due is 12 dollars", Charlie));
        using var beforeRenderer = new PdfPageRenderer(before);
        using var afterRenderer = new PdfPageRenderer(after);
        var options = new PdfCompareOptions { BeforeRenderer = beforeRenderer, AfterRenderer = afterRenderer };
        var beforeBytes = PdfCompactWriter.Save(before.Objects, PdfCompactOptions.Default);
        var afterBytes = PdfCompactWriter.Save(after.Objects, PdfCompactOptions.Default);

        var first = Describe(await PdfDocumentComparison.CompareAsync(before, after, options, CancellationToken.None));
        var second = Describe(await PdfDocumentComparison.CompareAsync(before, after, options, CancellationToken.None));

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).StartsWith("0>0:Unchanged");
        await Assert.That(first).Contains("\n-1>1:Inserted");
        await Assert.That(first).Contains("\n1>2:Changed");
        await Assert.That(first).Contains("|Replaced:10:12:");
        await Assert.That(first).Contains("\n2>3:Unchanged");
        await Assert.That(PdfCompactWriter.Save(before.Objects, PdfCompactOptions.Default)).IsEquivalentTo(beforeBytes);
        await Assert.That(PdfCompactWriter.Save(after.Objects, PdfCompactOptions.Default)).IsEquivalentTo(afterBytes);
    }

    /// <summary>A cancelled token stops the comparison.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsComparing()
    {
        using var document = PdfDocumentReader.Open(Build(Alpha), null);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(async () => await PdfDocumentComparison.CompareAsync(document, document, null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Opens a file with a drawing backend so it can be rendered.</summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The document.</returns>
    private static PdfDocument OpenDrawable(byte[] pdf) => PdfDocumentReader.OpenWith(pdf, new PdfOpenOptions { DrawingServices = ManagedTestRegistration.CreateServices() });

    /// <summary>Opens and compares two files.</summary>
    /// <param name="before">The first file.</param>
    /// <param name="after">The second file.</param>
    /// <returns>The differences.</returns>
    private static async Task<PdfComparisonResult> CompareAsync(byte[] before, byte[] after)
    {
        using var first = PdfDocumentReader.Open(before, null);
        using var second = PdfDocumentReader.Open(after, null);
        return await PdfDocumentComparison.CompareAsync(first, second, null, CancellationToken.None);
    }

    /// <summary>Builds a document with one line of text on each page.</summary>
    /// <param name="pages">Each page's text.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(params string[] pages) => Create(new(), null, pages);

    /// <summary>Builds a one-page document with a coloured box under its text.</summary>
    /// <param name="red">The box's red share.</param>
    /// <param name="blue">The box's blue share.</param>
    /// <returns>The file.</returns>
    private static byte[] BuildBoxed(float red, float blue) => Create(new(), (red, blue), [Alpha]);

    /// <summary>Builds a one-page document with a grey image under its text.</summary>
    /// <param name="gray">The image's grey level.</param>
    /// <returns>The file.</returns>
    private static byte[] BuildPictured(byte gray)
    {
        var creator = new PdfDocumentCreator(new());
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        var pixels = new byte[ImagePixels * ImagePixels];
        Array.Fill(pixels, gray);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, ImagePixels, ImagePixels, pixels), PdfImageOptions.Default, CancellationToken.None);
        using (var canvas = creator.BeginPage(Side, Side))
        {
            canvas.DrawImage(image, BoxStart, BoxStart, BoxSide, BoxSide);
            canvas.DrawText(font, TextSize, TextLeft, TextTop, Alpha);
            _ = canvas.Finish();
        }

        return creator.ToArray();
    }

    /// <summary>Writes a comparison result as text, so two results can be compared.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The text.</returns>
    private static string Describe(PdfComparisonResult result)
    {
        var text = new StringBuilder();
        foreach (var page in result.Pages)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{page.BeforeIndex}>{page.AfterIndex}:{page.Kind}:{page.Similarity}:{page.ChangedPixels}:{page.RotationChanged}");
            foreach (var change in page.TextChanges)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"|{change.Kind}:{change.BeforeText}:{change.AfterText}:{string.Join(',', change.BeforeRects)}:{string.Join(',', change.AfterRects)}");
            }

            _ = text.Append(CultureInfo.InvariantCulture, $"|{string.Join(',', page.PixelRegions)}\n");
        }

        foreach (var change in result.MetadataChanges)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{change.Field}:{change.Before}:{change.After}\n");
        }

        return text.ToString();
    }

    /// <summary>Builds a document from options with one line of text on each page.</summary>
    /// <param name="options">The document options.</param>
    /// <param name="pages">Each page's text.</param>
    /// <returns>The file.</returns>
    private static byte[] BuildWith(PdfDocumentCreatorOptions options, params string[] pages) => Create(options, null, pages);

    /// <summary>Builds a document with one line of text on each page, over an optional box.</summary>
    /// <param name="options">The document options.</param>
    /// <param name="box">The box's red and blue shares, or <see langword="null"/> for no box.</param>
    /// <param name="pages">Each page's text.</param>
    /// <returns>The file.</returns>
    private static byte[] Create(PdfDocumentCreatorOptions options, (float Red, float Blue)? box, string[] pages)
    {
        var creator = new PdfDocumentCreator(options);
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        foreach (var text in pages)
        {
            // The canvas is a ref struct, so it is drawn on here rather than handed to a delegate, which would get a copy.
            using var canvas = creator.BeginPage(Side, Side);
            if (box is { } fill)
            {
                canvas.FillRectangle(fill.Red, 0F, fill.Blue, BoxStart, BoxStart, BoxSide, BoxSide);
            }

            canvas.DrawText(font, TextSize, TextLeft, TextTop, text);
            _ = canvas.Finish();
        }

        return creator.ToArray();
    }
}
