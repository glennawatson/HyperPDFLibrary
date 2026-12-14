// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Writes generated flow documents and opens them again.</summary>
public sealed class FlowDocumentFuzzTests
{
    /// <summary>The longest tape a document is built from.</summary>
    private const int TapeLength = 1500;

    /// <summary>The number of documents.</summary>
    private const int Samples = 1500;

    /// <summary>A document is written with every page it reports, or its content is refused.</summary>
    /// <param name="cancellationToken">Cancels layout and writing.</param>
    [Test]
    public void AFlowIsWrittenOrRefused(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).Sample(
            tape =>
            {
                var choices = new Choices(tape);
                var creator = new PdfDocumentCreator(new() { Tagged = choices.Flag(), Title = "Flow" });
                var flow = new RandomFlow(choices, creator, cancellationToken);
                try
                {
                    var options = flow.MakeOptions();
                    var pages = PdfTextFlow.Add(creator, flow.MakeBlocks(), options, cancellationToken);
                    using var read = PdfDocumentReader.Open(creator.ToArray(), null);
                    return read.PageCount == pages;
                }
                catch (ArgumentException)
                {
                    return true;
                }
            },
            iter: Samples);
}
