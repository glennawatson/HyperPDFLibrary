// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the optimised file writer over documents of many sizes, and what it does when it cannot start.</summary>
public sealed class OptimizedFileWriterFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 40;

    /// <summary>The most pages, enough for several object streams.</summary>
    private const int MostPages = 150;

    /// <summary>The highest minor version of a PDF 1.x header.</summary>
    private const int LatestMinorVersion = 7;

    /// <summary>The kinds of source document.</summary>
    private enum Source
    {
        /// <summary>Plain pages.</summary>
        Plain = 0,

        /// <summary>One page and no file identifier.</summary>
        Bare = 1,

        /// <summary>Pages encrypted to open with no password.</summary>
        Encrypted = 2,
    }

    /// <summary>Every page of a rewritten document can be read back, with or without encryption and a file identifier.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task RewritesKeepEveryPage() =>
        Gen.Select(Gen.Int[1, MostPages], Gen.Bool, Gen.Bool, Gen.Enum<Source>()).SampleAsync(
            static async (pages, objectStreams, asynchronous, source) =>
            {
                using var document = PdfDocumentReader.Open(Build(source, pages), null);
                await using var output = new MemoryStream();
                var options = PdfOptimizeOptions.Smaller with { UseObjectStreams = objectStreams };
                if (asynchronous)
                {
                    _ = await PdfOptimizer.OptimizeAsync(document, output, options, new Watcher(), CancellationToken.None);
                }
                else
                {
                    Rewrite(document, output, options);
                }

                using var written = PdfDocumentReader.Open(output.ToArray(), null);
                return written.PageCount == (source == Source.Bare ? 1 : pages);
            },
            iter: Samples);

    /// <summary>A writer that cannot start gives itself back and leaves the graph to its caller.</summary>
    [Test]
    public void FailedStartsKeepTheGraph() =>
        Gen.Select(Gen.Int[1, MostPages], Gen.Bool, Gen.Int[0, LatestMinorVersion]).Sample(
            static (pages, objectStreams, minor) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(pages), null);
                var resources = new OptimizerResources();
                var graph = OptimizerGraph.Collect(document.Objects, false, null, resources);
                var version = string.Create(CultureInfo.InvariantCulture, $"1.{minor}");

                // Keeping encryption reads the store's trailer, which is not there.
                var thrown = Assert.Throws<NullReferenceException>(() => OptimizedFileWriter.Rent(graph, null!, new(objectStreams, true, version), new Watcher()));
                var count = graph.Count;
                var writer = OptimizedFileWriter.Rent(graph, document.Objects, new(objectStreams, false, version), new Watcher());
                writer.Return();
                writer.Return();
                return thrown is not null && count > 0;
            },
            iter: Samples);

    /// <summary>Optimises a document without progress, on this thread.</summary>
    /// <param name="document">The document.</param>
    /// <param name="output">The destination.</param>
    /// <param name="options">The options.</param>
    private static void Rewrite(PdfDocument document, Stream output, in PdfOptimizeOptions options) =>
        _ = PdfOptimizer.Optimize(document, output, options, null, CancellationToken.None);

    /// <summary>Builds a document.</summary>
    /// <param name="source">The kind.</param>
    /// <param name="pages">The pages wanted.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Source source, int pages) => source switch
    {
        Source.Plain => TestPdf.Create(pages),
        Source.Bare => MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>"),
        _ => EncryptionTestFiles.Encrypt(
            TestPdf.Create(pages),
            new() { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = string.Empty, OwnerPassword = TestPasswords.Create() },
            false),
    };

    /// <summary>Takes progress and writes each object as it is.</summary>
    private sealed class Watcher : IProgress<PdfOptimizeProgress>, IObjectTransformer
    {
        /// <inheritdoc/>
        public void Report(PdfOptimizeProgress value)
        {
        }

        /// <inheritdoc/>
        public PdfValue Transform(int oldNumber, PdfValue value) => value;

        /// <inheritdoc/>
        public void Progress(int written, int total, long bytes)
        {
        }
    }
}
