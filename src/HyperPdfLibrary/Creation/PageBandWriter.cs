// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace HyperPdfLibrary.Creation;

/// <summary>Writes the forms of headers and footers once the document's page count is known, filling in their page fields.</summary>
internal static class PageBandWriter
{
    /// <summary>The gap in points between items that share an alignment.</summary>
    private const float ItemGap = 6F;

    /// <summary>The default text size as a fraction of the body size.</summary>
    private const float TextScale = 0.9F;

    /// <summary>One half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>Gets the artifact that wraps a header's content.</summary>
    private static ReadOnlySpan<byte> HeaderMarker => "/Artifact <</Type /Pagination /Subtype /Header>> BDC\n"u8;

    /// <summary>Gets the artifact that wraps a footer's content.</summary>
    private static ReadOnlySpan<byte> FooterMarker => "/Artifact <</Type /Pagination /Subtype /Footer>> BDC\n"u8;

    /// <summary>Paints a band's form on a page and queues the form to be written when the document is finished.</summary>
    /// <param name="canvas">The page.</param>
    /// <param name="creator">The document.</param>
    /// <param name="job">The band and where it goes; its form is ignored and a new one reserved.</param>
    internal static void Place(ref PdfPageCanvas canvas, PdfDocumentCreator creator, in PageBandJob job)
    {
        var form = creator.Builder.Reserve();
        canvas.DrawPendingForm(form, job.IsHeader ? HeaderMarker : FooterMarker);
        creator.AddBandJob(job with { Form = form });
    }

    /// <summary>Writes every queued band's form.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="jobs">The bands, in page order.</param>
    /// <param name="totalPages">The number of pages in the document.</param>
    internal static void WriteAll(PdfDocumentCreator creator, List<PageBandJob> jobs, int totalPages)
    {
        foreach (var job in jobs)
        {
            var canvas = creator.BeginForm(job.Form, job.Options.PageWidth, job.Options.PageHeight);
            try
            {
                canvas.BeginOwnArtifact(job.IsHeader ? HeaderMarker : FooterMarker);
                Draw(ref canvas, job, totalPages);
                canvas.EndOwnArtifact();
                canvas.FinishAsForm();
            }
            finally
            {
                canvas.Dispose();
            }
        }
    }

    /// <summary>Fills in a text item's page fields.</summary>
    /// <param name="text">The text.</param>
    /// <param name="job">The page.</param>
    /// <param name="totalPages">The number of pages in the document.</param>
    /// <returns>The text to draw.</returns>
    internal static string ResolveFields(string text, in PageBandJob job, int totalPages)
    {
        if (!text.Contains('{', StringComparison.Ordinal))
        {
            return text;
        }

        var page = job.Section.FirstPageNumber is { } first ? first + job.SectionPage : job.DocumentPage;
        var culture = CultureInfo.InvariantCulture;
        return text
            .Replace(PdfPageBandText.SectionPagesField, job.Section.PageCount.ToString(culture), StringComparison.Ordinal)
            .Replace(PdfPageBandText.SectionPageField, (job.SectionPage + 1).ToString(culture), StringComparison.Ordinal)
            .Replace(PdfPageBandText.PagesField, totalPages.ToString(culture), StringComparison.Ordinal)
            .Replace(PdfPageBandText.PageField, page.ToString(culture), StringComparison.Ordinal);
    }

    /// <summary>Draws a band: its rule, then each alignment group of items.</summary>
    /// <param name="canvas">The form being drawn.</param>
    /// <param name="job">The band and its page.</param>
    /// <param name="totalPages">The number of pages in the document.</param>
    private static void Draw(ref PdfPageCanvas canvas, in PageBandJob job, int totalPages)
    {
        var options = job.Options;
        var band = job.Band;
        var left = options.Margin;
        var right = options.PageWidth - options.Margin;
        var bottom = job.IsHeader ? options.PageHeight - options.Margin - band.Height : options.Margin;
        if (band.Rule is { } rule)
        {
            var ruleY = job.IsHeader ? bottom - (band.Spacing * Half) : bottom + band.Height + (band.Spacing * Half);
            canvas.DrawLine(rule, left, ruleY, right, ruleY);
        }

        var texts = new string?[band.Items.Count];
        for (var i = 0; i < texts.Length; i++)
        {
            if (band.Items[i] is PdfPageBandText text)
            {
                texts[i] = ResolveFields(text.Text, job, totalPages);
            }
        }

        var middle = bottom + (band.Height * Half);
        DrawGroup(ref canvas, job, texts, PdfTableAlignment.Left, left, right, middle);
        DrawGroup(ref canvas, job, texts, PdfTableAlignment.Center, left, right, middle);
        DrawGroup(ref canvas, job, texts, PdfTableAlignment.Right, left, right, middle);
    }

    /// <summary>Draws the items that share an alignment side by side.</summary>
    /// <param name="canvas">The form being drawn.</param>
    /// <param name="job">The band and its page.</param>
    /// <param name="texts">The resolved text of each item, or <see langword="null"/> for an image.</param>
    /// <param name="alignment">The alignment of the group.</param>
    /// <param name="left">The left margin.</param>
    /// <param name="right">The right margin.</param>
    /// <param name="middle">The vertical middle of the band.</param>
    private static void DrawGroup(ref PdfPageCanvas canvas, in PageBandJob job, string?[] texts, PdfTableAlignment alignment, float left, float right, float middle)
    {
        var items = job.Band.Items;
        var width = MeasureGroup(job, texts, alignment);
        if (width < 0F)
        {
            return;
        }

        var x = alignment switch
        {
            PdfTableAlignment.Right => right - width,
            PdfTableAlignment.Center => ((left + right) * Half) - (width * Half),
            _ => left,
        };
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Alignment != alignment)
            {
                continue;
            }

            if (item is PdfPageBandText text)
            {
                var font = GetFont(text, job.Options);
                var size = GetSize(text, job.Options);
                var baseline = middle - ((font.GetAscent(size) + font.GetDescent(size)) * Half);
                canvas.DrawText(font, size, text.Color ?? job.Options.BodyColor, x, baseline, texts[i]);
            }
            else if (item is PdfPageBandImage image)
            {
                var height = image.Height ?? job.Band.Height;
                canvas.DrawImage(image.Image, x, middle - (height * Half), height / image.Image.AspectRatio, height);
            }

            x += Measure(item, texts[i], job) + ItemGap;
        }
    }

    /// <summary>Measures the items that share an alignment, with the gaps between them.</summary>
    /// <param name="job">The band and its page.</param>
    /// <param name="texts">The resolved text of each item, or <see langword="null"/> for an image.</param>
    /// <param name="alignment">The alignment of the group.</param>
    /// <returns>The width in points, or -1 when no item has the alignment.</returns>
    private static float MeasureGroup(in PageBandJob job, string?[] texts, PdfTableAlignment alignment)
    {
        var items = job.Band.Items;
        var width = -ItemGap;
        var count = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Alignment != alignment)
            {
                continue;
            }

            width += Measure(items[i], texts[i], job) + ItemGap;
            count++;
        }

        return count == 0 ? -1F : width;
    }

    /// <summary>Measures an item's width.</summary>
    /// <param name="item">The item.</param>
    /// <param name="text">The resolved text, for a text item.</param>
    /// <param name="job">The band and its page.</param>
    /// <returns>The width in points.</returns>
    private static float Measure(PdfPageBandItem item, string? text, in PageBandJob job) => item switch
    {
        PdfPageBandText textItem => GetFont(textItem, job.Options).Measure(text, GetSize(textItem, job.Options)),
        PdfPageBandImage image => (image.Height ?? job.Band.Height) / image.Image.AspectRatio,
        _ => 0F,
    };

    /// <summary>Gets a text item's font.</summary>
    /// <param name="text">The item.</param>
    /// <param name="options">The flow's options.</param>
    /// <returns>The font.</returns>
    private static PdfCanvasFont GetFont(PdfPageBandText text, PdfFlowOptions options) => text.Font ?? options.BodyFont;

    /// <summary>Gets a text item's size.</summary>
    /// <param name="text">The item.</param>
    /// <param name="options">The flow's options.</param>
    /// <returns>The size in points.</returns>
    private static float GetSize(PdfPageBandText text, PdfFlowOptions options) => text.FontSize ?? (options.BodySize * TextScale);
}
