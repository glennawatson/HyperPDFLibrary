// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that page-label ranges retain their first numbers, prefixes and style when written and reopened.</summary>
public sealed class PdfDocumentPageLabelsFuzzTests
{
    /// <summary>The number of pages in each generated document.</summary>
    private const int Pages = 4;

    /// <summary>The number of generated documents.</summary>
    private const int Samples = 32;

    /// <summary>Splitting ranges does not change the text of pages before the split.</summary>
    [Test]
    public void RangesPreserveTheNumberingOfEachPage() =>
        Gen.Select(Gen.Int[1, Pages - 1], Gen.Byte, Gen.Bool).Sample(
            static (split, offset, prefix) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(Pages);
                if (PdfDocumentPageLabels.GetRanges(doc).Length != 0 || PdfDocumentLabels.GetPageLabel(doc, 0) is not null)
                {
                    return false;
                }

                var text = prefix ? "章" : string.Empty;
                foreach (var style in Enum.GetValues<PdfPageLabelStyle>())
                {
                    var first = new PdfPageLabelRange(0, PdfPageLabelStyle.Decimal, string.Empty, offset + 1);
                    var next = new PdfPageLabelRange(split, style, text, 1);
                    PdfDocumentPageLabels.SetRanges(doc, [first, next]);
                    using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                    if (!PdfDocumentPageLabels.GetRanges(saved).AsSpan().SequenceEqual([first, next]))
                    {
                        return false;
                    }

                    for (var i = 0; i < Pages; i++)
                    {
                        var expected = i < split ? (first.FirstNumber + i).ToString(CultureInfo.InvariantCulture) : Label(style, text, i - split);
                        if (PdfDocumentLabels.GetPageLabel(saved, i) != expected || PdfDocumentLabels.GetPageLabel(doc, i) != expected)
                        {
                            return false;
                        }
                    }
                }

                return PdfDocumentLabels.GetPageLabel(doc, Pages) is null;
            },
            iter: Samples);

    /// <summary>Unrecognized style names do not add a number to the range's prefix.</summary>
    [Test]
    public void UnknownStyleKeepsItsPrefix() =>
        Gen.OneOf("Z", "unknown").Sample(static spelling =>
        {
            using var doc = PdfDocumentReader.Open(
                MiniPdf.Build(
                $"<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /{spelling} /P (chapter) >>] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>"),
                null);
            return PdfDocumentPageLabels.GetRanges(doc).Single().Style == PdfPageLabelStyle.None && PdfDocumentLabels.GetPageLabel(doc, 0) == "chapter";
        });

    /// <summary>A failed replacement leaves the old range in place.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task InvalidRangesDoNotChangeTheTree() =>
        Gen.Byte.SampleAsync(static async number =>
        {
            using var doc = FormDesignDocuments.OpenPlain(Pages);
            var valid = new PdfPageLabelRange(0, PdfPageLabelStyle.Decimal, "p", number + 1);
            PdfDocumentPageLabels.SetRanges(doc, [valid]);
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [])).Throws<ArgumentException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [null!])).Throws<ArgumentNullException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [valid, null!])).Throws<ArgumentNullException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [valid with { FirstNumber = int.MaxValue }])).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [valid with { StartPage = 1 }])).Throws<ArgumentException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [valid, valid])).Throws<ArgumentException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [valid, valid with { StartPage = Pages }])).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => PdfDocumentPageLabels.SetRanges(doc, [valid with { FirstNumber = 0 }])).Throws<ArgumentOutOfRangeException>();
            await Assert.That(PdfDocumentPageLabels.GetRanges(doc).Single()).IsEqualTo(valid);
        });

    /// <summary>Formats one of the first three labels without using the production formatter.</summary>
    /// <param name="style">The numbering style.</param>
    /// <param name="prefix">The text before the number.</param>
    /// <param name="index">The position within the range.</param>
    /// <returns>The complete label, or null for an empty label.</returns>
    private static string? Label(PdfPageLabelStyle style, string prefix, int index)
    {
        var suffix = style switch
        {
            PdfPageLabelStyle.Decimal => (index + 1).ToString(CultureInfo.InvariantCulture),
            PdfPageLabelStyle.UpperLetters => ((char)('A' + index)).ToString(),
            PdfPageLabelStyle.LowerLetters => ((char)('a' + index)).ToString(),
            PdfPageLabelStyle.UpperRoman => new string('I', index + 1),
            PdfPageLabelStyle.LowerRoman => new string('i', index + 1),
            _ => string.Empty,
        };
        return prefix.Length + suffix.Length == 0 ? null : prefix + suffix;
    }
}
