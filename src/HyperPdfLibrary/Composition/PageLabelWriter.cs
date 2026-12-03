// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Writes the page labels (ISO 32000-2 12.4.2) of the composed pages, so a reader shows the same page numbers the pages do,
/// such as i to iv for front matter and 1 onwards for the body. Nothing is written when every page shows its place in the document.
/// </summary>
internal static class PageLabelWriter
{
    /// <summary>The values each range takes in the number tree: its first page and its label dictionary.</summary>
    private const int EntryLength = 2;

    /// <summary>Writes the labels.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="pages">The composed pages.</param>
    /// <param name="firstPage">The zero-based index of the first composed page in the document.</param>
    internal static void Write(PdfDocumentCreator creator, List<PagePlan> pages, int firstPage)
    {
        var plain = true;
        foreach (var page in pages)
        {
            plain &= page.Section.Setup.PageNumberFormat == PdfNumberFormat.Decimal && page.DisplayNumber == firstPage + page.Number;
        }

        var builder = creator.Builder;
        if (plain || builder.CatalogEntries.GetDictionary(KnownName.PageLabels) is not null)
        {
            return;
        }

        var names = builder.Names;
        var nums = new PdfArray(null, (pages.Count + 1) * EntryLength);
        if (firstPage > 0)
        {
            nums.Add(PdfValue.FromInteger(0));
            nums.Add(PdfValue.FromDictionary(CreateRange(names, PdfNumberFormat.Decimal, 1)));
        }

        PagePlan? before = null;
        foreach (var page in pages)
        {
            var format = page.Section.Setup.PageNumberFormat;
            var continues = before is not null && before.Section.Setup.PageNumberFormat == format && page.DisplayNumber == before.DisplayNumber + 1;
            if (!continues)
            {
                nums.Add(PdfValue.FromInteger(firstPage + page.Number - 1));
                nums.Add(PdfValue.FromDictionary(CreateRange(names, format, page.DisplayNumber)));
            }

            before = page;
        }

        var tree = new PdfDictionary(null);
        tree.Set(KnownName.Nums, PdfValue.FromArray(nums));
        builder.CatalogEntries.Set(KnownName.PageLabels, PdfValue.FromDictionary(tree));
    }

    /// <summary>Makes the label dictionary of a run of pages.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="format">How the numbers are written.</param>
    /// <param name="start">The number of the run's first page.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary CreateRange(PdfNameTable names, PdfNumberFormat format, int start)
    {
        var range = new PdfDictionary(null);
        var style = format switch
        {
            PdfNumberFormat.LowerRoman => "r",
            PdfNumberFormat.UpperRoman => "R",
            PdfNumberFormat.LowerAlpha => "a",
            PdfNumberFormat.UpperAlpha => "A",
            _ => "D",
        };
        range.Set(names.Intern("S"), PdfValue.FromName(names.Intern(style)));
        if (start != 1)
        {
            range.Set(names.Intern("St"), PdfValue.FromInteger(Math.Max(1, start)));
        }

        return range;
    }
}
