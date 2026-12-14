// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that Markdown blocks, pictures, links and notes keep their visible content through composition.</summary>
public sealed class PdfMarkdownFuzzTests
{
    /// <summary>Page height for composing the generated blocks.</summary>
    private const int PageHeight = 440;

    /// <summary>Number of generated documents to compose.</summary>
    private const int Samples = 12;

    /// <summary>Local and remote image requests reach only the supplied resolver, according to the selected policy.</summary>
    /// <param name="cancellationToken">Cancels conversion.</param>
    [Test]
    public void ImageRequestsRespectTheOptions(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample((number, remote, allowed, supply) =>
        {
            var alt = $"Chart{number}";
            var url = remote ? $"https://example.test/{number}" : $"images/{number}";
            var title = $"Title{number}";
            PdfMarkdownImageRequest? actual = null;
            var options = new PdfMarkdownOptions { AllowRemoteImages = allowed, ResolveImage = Resolve };
            var result = PdfMarkdown.Convert($"![{alt}]({url} '{title}')", options, cancellationToken);
            var run = ((PdfParagraph)result.Blocks.Single()).Inlines.Cast<PdfRun>().Single();
            var requested = !remote || allowed;
            var expectedRequest = requested ? new PdfMarkdownImageRequest(url, alt, title) : null;
            var expectedIssue = requested ? PdfMarkdownIssue.MissingAsset : PdfMarkdownIssue.RemoteAsset;
            return actual == expectedRequest && run.Text == (requested && supply ? title : $"[{alt}]")
                && (requested && supply ? result.Diagnostics.Count == 0 : result.Diagnostics.Single().Issue == expectedIssue);

            PdfInline? Resolve(PdfMarkdownImageRequest request)
            {
                actual = request;
                return supply ? new PdfRun(title) : null;
            }
        });

    /// <summary>Headings, tables, references, quotes, lists and code survive as selectable text on the written pages.</summary>
    /// <param name="cancellationToken">Cancels parsing and layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task BlockTextSurvivesWriting(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(
            async (suffix, omitHtml, tagged) =>
            {
                var title = $"Chapter{suffix:X2}";
                var table = $"Cell{suffix:X2}";
                var code = $"Code{suffix:X2}";
                var source = $"""
                    # {title}

                    *Italic*, **bold**, ~~deleted~~ and [a reference][ref]. A footnote[^note].

                    > Quoted paragraph

                    - Apple
                    - Pear

                    1. One
                    2. Two

                    | Column | Other |
                    | :--- | ---: |
                    | {table} | More |

                    ~~~
                    {code}
                    ~~~

                    ---

                    <div>HtmlOnly</div>

                    [ref]: https://example.test/
                    [^note]: Note text
                    """;
                var converted = PdfMarkdown.Convert(source, new() { OmitRawHtml = omitHtml }, cancellationToken);
                await Assert.That(converted.Diagnostics.Any(static note => note.Issue == PdfMarkdownIssue.RawHtml && note.Line > 0 && note.Message.Length > 0)).IsTrue();
                var creator = CompositionKit.CreateCreator(tagged);
                var composition = CompositionKit.Compose(creator, PageHeight, [.. converted.Blocks]);
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                var text = string.Join(" ", Enumerable.Range(0, report.PageCount).Select(i => PdfDocumentText.GetTextPage(document, i).Text));
                await Assert.That(text).Contains(title);
                await Assert.That(text).Contains(table);
                await Assert.That(text).Contains(code);
                await Assert.That(text.Contains("HtmlOnly", StringComparison.Ordinal)).IsEqualTo(!omitHtml);
            },
            iter: Samples);
}
