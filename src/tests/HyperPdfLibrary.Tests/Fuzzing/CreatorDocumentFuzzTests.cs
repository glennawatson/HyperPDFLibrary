// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Makes generated calls on a document creator and opens what it writes.</summary>
public sealed class CreatorDocumentFuzzTests
{
    /// <summary>The longest tape a document is made from.</summary>
    private const int TapeLength = 1200;

    /// <summary>The number of documents.</summary>
    private const int Samples = 1500;

    /// <summary>Whatever the calls, the document is written with the pages the creator counts.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task GeneratedCallsWriteADocument(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).SampleAsync(
            async tape =>
            {
                var choices = new Choices(tape);
                using var source = PdfDocumentReader.Open(MakeSource(), null);
                var creator = new PdfDocumentCreator(RandomCreator.MakeOptions(choices));
                var calls = new RandomCreator(choices, creator, source, cancellationToken);
                await calls.RunAsync();
                var pages = creator.PageCount;
                if (pages == 0)
                {
                    _ = creator.BeginPage(1F, 1F).Finish();
                    pages++;
                }

                try
                {
                    var bytes = await WriteAsync(creator, choices.Flag(), cancellationToken);
                    if (!IsClosed(creator))
                    {
                        return false;
                    }

                    if (calls.Damaged)
                    {
                        return true;
                    }

                    using var read = PdfDocumentReader.Open(bytes, null);
                    return read.PageCount == pages;
                }
                catch (ArgumentException)
                {
                    // What only shows as wrong once every page is there, such as parts past the last page.
                    return true;
                }
            },
            iter: Samples);

    /// <summary>Makes a small tagged document to copy pages from.</summary>
    /// <returns>The document's bytes.</returns>
    private static byte[] MakeSource()
    {
        var creator = CompositionKit.CreateCreator(true);
        _ = creator.BeginPage(1F, 1F).Finish();
        _ = creator.BeginPage(1F, 1F).Finish();
        return creator.ToArray();
    }

    /// <summary>Checks that a written document takes no more pages.</summary>
    /// <param name="creator">The document.</param>
    /// <returns>Whether a new page was refused.</returns>
    private static bool IsClosed(PdfDocumentCreator creator)
    {
        try
        {
            using var canvas = creator.BeginPage(1F, 1F);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>Writes a document to bytes one of the ways there are.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="stream">Whether to save to a stream.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The bytes.</returns>
    private static async Task<byte[]> WriteAsync(PdfDocumentCreator creator, bool stream, CancellationToken cancellationToken)
    {
        if (!stream)
        {
            return creator.ToArray();
        }

        await using var destination = new MemoryStream();
        _ = await creator.SaveAsync(destination, cancellationToken);
        _ = creator.Save(destination);
        return creator.ToArray();
    }
}
