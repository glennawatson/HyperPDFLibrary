// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the resource usage scan copes with any mix of operators over well and badly formed resources.</summary>
public sealed class ContentUsageScannerFuzzTests
{
    /// <summary>The number of generated documents to scan.</summary>
    private const int Samples = 400;

    /// <summary>The number of times each document is scanned.</summary>
    private const int Scans = 2;

    /// <summary>A stream length longer than the whole file.</summary>
    private const int LongLength = 100_000;

    /// <summary>The most added to the wrong length.</summary>
    private const int MostWrong = 1000;

    /// <summary>The most operators in one page's content.</summary>
    private const int MostOperators = 30;

    /// <summary>The number of forms drawn to pass the measured walk limit.</summary>
    private const int ManyDraws = 70;

    /// <summary>The object number of the image.</summary>
    private const int ImageNumber = 6;

    /// <summary>More resource dictionaries than a pooled scanner keeps.</summary>
    private const int ManyForms = 4100;

    /// <summary>The object number of the first of many forms.</summary>
    private const int FirstFormNumber = 5;

    /// <summary>A catalog with only pages.</summary>
    private const string PlainCatalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>A page tree with one page.</summary>
    private const string PageTree = "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 100 100] >>";

    /// <summary>The operator sequences content is built from.</summary>
    private static readonly string[] Operators =
    [
        "q",
        "Q",
        "200 0 0 200 0 0 cm",
        "0 0 0 0 0 0 cm",
        "0 cm",
        "0.5 g",
        "0 G",
        "1 0 0 rg",
        "1 0 0 RG",
        "0 0 0 1 k",
        "0 0 0 1 K",
        "/DeviceGray cs",
        "/DeviceRGB CS",
        "/DeviceCMYK cs",
        "/Cs1 cs",
        "/Pattern cs /P1 scn",
        "/P2 SCN",
        "/Missing scn",
        "1 scn",
        "scn",
        "/Sh sh",
        "/OC /Pr BDC EMC",
        "/OC << >> BDC EMC",
        "/OC /Pr DP",
        "MP",
        "/Im Do",
        "/Fm Do",
        "/Loop Do",
        "/Bare Do",
        "/Ps Do",
        "/Direct Do",
        "/Bad Do",
        "/Nope Do",
        "Do",
        "/F1 12 Tf",
        "/T3 12 Tf",
        "/T3n 12 Tf",
        "/Inline 12 Tf",
        "/Nope 9 Tf",
        "/GS1 gs",
        "/GS2 gs",
        "/GS3 gs",
        "/Nope gs",
        "BI /W 1 /H 1 /BPC 8 /CS /G ID a EI",
        "BT ET",
    ];

    /// <summary>The interactive form entries of the catalog: none, without defaults, and with default fonts.</summary>
    private static readonly string[] Forms =
    [
        string.Empty,
        "/AcroForm << /Fields [] >>",
        "/AcroForm << /Fields [] /DR << /Font << /Helv 8 0 R /Own << /Type /Font >> >> >> >>",
    ];

    /// <summary>The page's resources entry: absent, empty, and full.</summary>
    private static readonly string[] PageResources = [string.Empty, "/Resources << >>", "/Resources 4 0 R"];

    /// <summary>Content that stops the reader part way.</summary>
    private static readonly string[] Endings = [string.Empty, "(open", "<< /A", "BI /W 1 ID"];

    /// <summary>Every document scans to completion, and the image is only recorded once it has been drawn.</summary>
    [Test]
    public void AnyContentCanBeScanned()
    {
        var content = Gen.Select(Gen.OneOf(Operators).Array[0, MostOperators], Gen.OneOf(Endings))
            .Select(static (operators, ending) => $"{string.Join(' ', operators)} {ending}");
        Gen.Select(content, content, Gen.OneOf(Forms), Gen.OneOf(PageResources), Gen.Bool).Sample(
            static (page, form, acroForm, resources, repeat) =>
            {
                var drawn = repeat ? $"{page} {string.Join(' ', Enumerable.Repeat("/Fm Do /Loop Do", ManyDraws))}" : page;
                using var document = PdfDocumentReader.Open(Build(drawn, form, acroForm, resources), null);
                var sound = true;

                // The second scan reuses the pooled scanner and its spare sets.
                for (var scan = 0; scan < Scans; scan++)
                {
                    var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
                    scanner.ScanDocument(scan == 0 ? null : new Progress<PdfOptimizeProgress>(), CancellationToken.None);
                    sound &= scanner.Images.Keys.All(static number => number == ImageNumber);
                    scanner.Return();
                    scanner.Return();
                }

                return sound;
            },
            iter: Samples);
    }

    /// <summary>A form that cannot be read stops the walk, and the resources it was drawn from are kept whole.</summary>
    [Test]
    public void AnUnreadableFormKeepsItsResources() =>
        Gen.Int[1, MostWrong].Sample(
            static wrong =>
            {
                var file = MiniPdf.Build(
                    PlainCatalog,
                    PageTree,
                    "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /Bad 5 0 R >> >> /Contents 4 0 R >>",
                    MiniPdf.Stream(string.Empty, "/Bad Do"),
                    $"<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Length {LongLength + wrong} >>\nstream\n0 g\nendstream");

                // Without recovery, a wrong length is an error when the form is first read.
                using var document = PdfDocumentReader.OpenWith(file, PdfOpenOptions.Default with { Recovery = false });
                var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
                scanner.ScanDocument(null, CancellationToken.None);
                var kept = scanner.UnsafeResources.Count;
                scanner.Return();
                return kept == 1;
            },
            iter: Samples);

    /// <summary>A scanner that grew very large is not kept for the next document.</summary>
    [Test]
    public void AnOvergrownScannerIsEmptied() =>
        Gen.Select(Gen.Int[ManyForms, ManyForms + MostOperators], Gen.Char.AlphaNumeric.Array[1, MostOperators]).Sample(
            static (count, shading) =>
            {
                var content = $"/{new string(shading)} sh";
                var names = string.Join(' ', Enumerable.Range(0, count).Select(static i => $"/F{i} {i + FirstFormNumber} 0 R"));
                var forms = Enumerable.Range(0, count)
                    .Select(_ => MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /ProcSet [] >>", content));
                var draws = string.Join(' ', Enumerable.Range(0, count).Select(static i => $"/F{i} Do"));
                string[] head =
                [
                    PlainCatalog,
                    PageTree,
                    $"<< /Type /Page /Parent 2 0 R /Resources << /XObject << {names} >> >> /Contents 4 0 R >>",
                    MiniPdf.Stream(string.Empty, draws),
                ];
                using var document = PdfDocumentReader.Open(MiniPdf.Build([.. head, .. forms]), null);
                var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
                scanner.ScanDocument(null, CancellationToken.None);
                var grew = scanner.UsedNames.Count > count;
                scanner.Return();
                return grew && scanner.UsedNames.Count == 0;
            },
            iter: 1 + 1);

    /// <summary>Builds a document whose resources hold every kind of entry the scan treats differently.</summary>
    /// <param name="page">The page's content.</param>
    /// <param name="form">A form's content.</param>
    /// <param name="acroForm">The catalog's interactive form entry.</param>
    /// <param name="pageResources">The page's resources entry.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(string page, string form, string acroForm, string pageResources)
    {
        const string Resources =
            "<< /XObject << /Im 6 0 R /Fm 7 0 R /Loop 9 0 R /Bare 10 0 R /Ps 11 0 R /Bad 18 0 R /Direct 1 >> "
            + "/Font << /F1 8 0 R /T3 12 0 R /T3n 13 0 R /Inline << /Type /Font /Subtype /Type1 >> >> "
            + "/ExtGState << /GS1 << /SMask << /G 7 0 R >> /Font [8 0 R 10] >> /GS2 << /SMask /None /Font [1 10] >> /GS3 << /Font [] >> >> "
            + "/Pattern << /P1 14 0 R /P2 15 0 R >> >>";
        return MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R {acroForm} >>",
            PageTree,
            $"<< /Type /Page /Parent 2 0 R /UserUnit 2 {pageResources} /Contents 5 0 R /Annots [16 0 R 17 0 R 5] >>",
            Resources,
            MiniPdf.Stream(string.Empty, page),
            MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 4 /Height 4 /ColorSpace /DeviceGray /BitsPerComponent 8", "0123456789abcdef"),
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Matrix [2 0 0 2 0 0] /Resources 4 0 R", form),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "/Loop Do /Im Do"),
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Matrix [1 0]", "0 g /Im Do"),
            MiniPdf.Stream("/Type /XObject /Subtype /PS", "showpage"),
            "<< /Type /Font /Subtype /Type3 /Resources << /XObject << /Im 6 0 R /Fm 7 0 R /Ps 11 0 R /Direct 1 >> /Font << /F1 8 0 R /Own << >> >> >> >>",
            "<< /Type /Font /Subtype /Type3 >>",
            MiniPdf.Stream("/Type /Pattern /PatternType 1 /BBox [0 0 1 1]", "/Im Do"),
            "<< /Type /Pattern /PatternType 2 >>",
            "<< /Type /Annot /Subtype /Stamp /Rect [0 0 1 1] /AP << /N << /On 10 0 R /Off 7 0 R >> /D 14 0 R >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>",
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Filter /FlateDecode", "not compressed"));
    }
}
