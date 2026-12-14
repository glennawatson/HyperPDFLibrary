// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Generates files to sanitize, split and search, and checks what is removed, planned and read.</summary>
public sealed class PdfDocumentCleanupFuzzTests
{
    /// <summary>The most pages generated.</summary>
    private const int MostPages = 5;

    /// <summary>The most outline entries, names or annotations generated.</summary>
    private const int MostEntries = 5;

    /// <summary>The object number of the first page.</summary>
    private const int FirstPage = 3;

    /// <summary>How far past an entry's index, from the outline root, the entry after it is.</summary>
    private const int SecondEntry = 2;

    /// <summary>The number of files tried.</summary>
    private const int Samples = 500;

    /// <summary>The deepest tag chain generated.</summary>
    private const int DeepestTag = 3;

    /// <summary>A page tree with no pages.</summary>
    private const string NoPages = "<< /Type /Pages /Count 0 /Kids [] >>";

    /// <summary>A catalog over the page tree in object 2.</summary>
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>A web capture name and whether the catalog has spider information.</summary>
    private static readonly Gen<Capture> Captures = Gen.Select(
        Gen.Int[0, MostEntries],
        Gen.Int[0, MostEntries],
        Gen.Bool,
        Gen.Int[0, MostEntries],
        static (ids, urls, spider, version) => new Capture(ids, urls, spider, version));

    /// <summary>An outline plan starts at the first page and gives each page named by an entry one start.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PlansByOutlineCoverEveryPageOnce(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MostPages], Gen.Int[0, MostPages + 1].Array[0, MostEntries], Gen.Bool).SampleAsync(
            async (pages, targets, early) =>
            {
                using var document = PdfDocumentReader.Open(OutlinedFile(pages, targets), null);
                var parts = PdfDocumentSplitting.PlanByOutline(document);
                var starts = targets.Where(target => target < pages).Distinct().Order().ToList();
                if (starts.Count == 0 || starts[0] != 0)
                {
                    starts.Insert(0, 0);
                }

                if (!parts.Select(static part => part.FirstPage).SequenceEqual(starts) || parts.Sum(static part => part.PageCount) != pages)
                {
                    return false;
                }

                // Leaving a split after its first part is allowed.
                if (early)
                {
                    await using var first = PdfDocumentSplitting.SplitAsync(document, parts, cancellationToken).GetAsyncEnumerator(cancellationToken);
                    return await first.MoveNextAsync();
                }

                var count = 0;
                using var second = new CancellationTokenSource();
                await foreach (var part in PdfDocumentSplitting.SplitAsync(document, parts, cancellationToken).WithCancellation(second.Token))
                {
                    using var opened = PdfDocumentReader.Open(part.Bytes, null);
                    count += opened.PageCount;
                }

                return count == pages;
            },
            iter: Samples,
            threads: 1);

    /// <summary>A search gives the same pages whether it is read to the end or left early.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task SearchesCanBeLeftEarly(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MostPages], Gen.Int[1, MostPages], Gen.Char['a', 'z']).SampleAsync(
            async (pages, lines, letter) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.CreateTextFilled(pages, lines), null);
                var term = letter.ToString();
                var found = new List<int>();
                using var second = new CancellationTokenSource();
                await foreach (var match in PdfDocumentText.FindAsync(document, term, default, cancellationToken).WithCancellation(second.Token))
                {
                    found.Add(match.PageIndex);
                }

                await using var early = PdfDocumentText.FindAsync(document, term, default, cancellationToken).GetAsyncEnumerator(cancellationToken);
                return await early.MoveNextAsync() ? early.Current.PageIndex == found[0] : found.Count == 0;
            },
            iter: MostEntries * MostPages,
            threads: 1);

    /// <summary>Web capture is read when the catalog has spider information or any content set name, and not otherwise.</summary>
    [Test]
    public void WebCaptureIsReadWhenAnyPartIsPresent() =>
        Captures.Sample(
            static capture =>
            {
                var spider = capture.Spider ? string.Create(CultureInfo.InvariantCulture, $" /SpiderInfo << /V {capture.Version} >>") : string.Empty;
                var catalog = $"<< /Type /Catalog /Pages 2 0 R /Names << /IDS {NameList(capture.Ids)} /URLS {NameList(capture.Urls)} >>{spider} >>";
                using var document = PdfDocumentReader.Open(MiniPdf.Build(catalog, NoPages), null);
                var read = PdfDocumentWebCapture.GetWebCapture(document);
                var advice = PdfDocumentTagAdvice.Get(document).Length == PdfDocumentTagAdvice.Get(document, CancellationToken.None).Length;
                return advice && (read is not null) == (capture.Spider || capture.Ids > 0 || capture.Urls > 0);
            },
            iter: Samples);

    /// <summary>A tag with no group it can be found in cannot be nested, however long its chain of parents.</summary>
    [Test]
    public void ATagOutsideTheDocumentCannotBeNested() =>
        Gen.Select(Gen.Int[0, DeepestTag], Gen.Int[1, int.MaxValue]).Sample(
            static (depth, number) =>
            {
                using var document = PdfDocumentReader.Open(MiniPdf.Build(Catalog, NoPages), null);
                var dictionary = new PdfDictionary(document.Objects);
                PdfStructureElement? parent = null;
                for (var i = 0; i < depth; i++)
                {
                    parent = new(dictionary, new(number, 0), parent);
                }

                try
                {
                    PdfDocumentStructureEditing.Nest(document, new(dictionary, new(number, 0), parent));
                    return false;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            },
            iter: Samples);

    /// <summary>Writes a name tree leaf of generated names.</summary>
    /// <param name="count">The number of names.</param>
    /// <returns>The leaf.</returns>
    private static string NameList(int count)
    {
        var names = new StringBuilder("<< /Names [");
        for (var i = 0; i < count; i++)
        {
            _ = names.Append(CultureInfo.InvariantCulture, $" (set{i}) << /S /SPS >>");
        }

        return names.Append(" ] >>").ToString();
    }

    /// <summary>Builds pages with an outline entry for each target.</summary>
    /// <param name="pages">The page count.</param>
    /// <param name="targets">The page each entry points to; a number past the last page names a missing object.</param>
    /// <returns>The file.</returns>
    private static byte[] OutlinedFile(int pages, int[] targets)
    {
        var root = FirstPage + pages;
        var kids = string.Join(' ', Enumerable.Range(FirstPage, pages).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var first = targets.Length == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/First {root + 1} 0 R");
        List<string> objects =
        [
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages 2 0 R /Outlines {root} 0 R >>"),
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {pages} /Kids [{kids}] >>"),
            .. Enumerable.Repeat("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>", pages),
            $"<< {first} >>",
        ];
        for (var i = 0; i < targets.Length; i++)
        {
            var target = targets[i] < pages ? FirstPage + targets[i] : root + targets.Length + targets[i];
            var next = i + 1 < targets.Length ? string.Create(CultureInfo.InvariantCulture, $" /Next {root + i + SecondEntry} 0 R") : string.Empty;
            objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Title (entry) /Parent {root} 0 R /Dest [{target} 0 R /Fit]{next} >>"));
        }

        return MiniPdf.Build([.. objects]);
    }

    /// <summary>The web capture entries of a catalog.</summary>
    /// <param name="Ids">The names by identifier.</param>
    /// <param name="Urls">The names by address.</param>
    /// <param name="Spider">Whether there is spider information.</param>
    /// <param name="Version">Its version.</param>
    private sealed record Capture(int Ids, int Urls, bool Spider, int Version);
}
