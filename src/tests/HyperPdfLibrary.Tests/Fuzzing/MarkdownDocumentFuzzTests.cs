// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Converts generated Markdown with generated options, and composes the blocks into a document.</summary>
public sealed class MarkdownDocumentFuzzTests
{
    /// <summary>The longest tape a document is built from.</summary>
    private const int TapeLength = 300;

    /// <summary>The number of documents.</summary>
    private const int Samples = 1500;

    /// <summary>The page height.</summary>
    private const float PageHeight = 500F;

    /// <summary>The nesting limits tried, mostly small so deep content is flattened.</summary>
    private static readonly int[] Nestings = [16, 0, 1, 2];

    /// <summary>Any Markdown converts, converts the same way twice and composes without clashing names.</summary>
    /// <param name="cancellationToken">Cancels conversion and layout.</param>
    [Test]
    public void AnyMarkdownConvertsAndComposes(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).Sample(
            tape =>
            {
                var choices = new Choices(tape);
                var creator = CompositionKit.CreateCreator(choices.Flag());
                var options = MakeOptions(choices, creator);
                var source = RandomMarkdown.Create(choices);
                var given = choices.Uncommon() ? null : options;
                var first = PdfMarkdown.Convert(source, given, cancellationToken);
                var second = PdfMarkdown.Convert(source, given, cancellationToken);
                var composition = CompositionKit.Compose(creator, PageHeight, [.. first.Blocks]);
                var planned = PdfComposer.Plan(creator, composition, null, cancellationToken);
                var report = PdfComposer.Compose(creator, composition, null, cancellationToken);
                using var read = PdfDocumentReader.Open(creator.ToArray(), null);
                return read.PageCount == report.PageCount
                    && planned.PageCount == report.PageCount
                    && first.Blocks.Count == second.Blocks.Count
                    && first.Diagnostics.SequenceEqual(second.Diagnostics)
                    && !report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.DuplicateTarget);
            },
            iter: Samples);

    /// <summary>Makes conversion options, supplying some pictures and not others.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="creator">The document.</param>
    /// <returns>The options.</returns>
    private static PdfMarkdownOptions MakeOptions(Choices choices, PdfDocumentCreator creator)
    {
        var supply = choices.Flag();
        return new()
        {
            AllowRemoteImages = choices.Flag(),
            OmitRawHtml = choices.Flag(),
            CodeFamily = choices.Flag() ? PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Fixed) : null,
            CodeBlockStyle = choices.Uncommon() ? PdfStyleNames.Quote : null,
            CodeBlockShading = choices.Flag() ? PdfCanvasColor.Gray(1F) : null,
            MaximumNesting = choices.Pick(Nestings),
            ResolveImage = choices.Uncommon() ? null : request => supply ? new PdfRun(request.Source) : null,
        };
    }
}
