// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Json;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both JSON export entry points and reimports their output into an independent document.</summary>
public sealed class PdfJsonExporterFuzzTests
{
    /// <summary>The number of documents sampled per test.</summary>
    private const int DocumentSamples = 80;

    /// <summary>Export options select the stream representation without changing the objects read back.</summary>
    /// <param name="cancellationToken">Cancels exporting and applying JSON.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ExportApplyPreservesObjects(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.Int, Gen.Enum<PdfJsonStreamData>(), Gen.Bool)
            .SampleAsync(
                async (bytes, number, mode, indent) =>
                {
                    var hex = Convert.ToHexString(bytes);
                    var file = MiniPdf.Build(
                        "<< /Type /Catalog /Pages 2 0 R /Item 3 0 R >>",
                        "<< /Type /Pages /Kids [] /Count 0 >>",
                        string.Create(CultureInfo.InvariantCulture, $"[true false null {number} 0.5 /Name << /Bytes <{hex}> >>]"),
                        MiniPdf.Stream("/Filter /ASCIIHexDecode", $"{hex}>"),
                        "null");
                    using var original = PdfDocumentReader.Open(file, null);
                    using var copy = PdfDocumentReader.Open(file, null);
                    var options = PdfJsonOptions.Default with { StreamData = mode, Indented = indent };
                    await using var first = new MemoryStream();
                    await PdfJsonExporter.ExportAsync(original, first, options, cancellationToken);
                    first.Position = 0;
                    var count = await PdfJsonUpdater.ApplyAsync(copy, first, cancellationToken);
                    await using var second = new MemoryStream();
                    await using (var writer = new Utf8JsonWriter(second, new JsonWriterOptions { Indented = indent }))
                    {
                        PdfJsonExporter.Write(copy, writer, options, cancellationToken);
                        await writer.FlushAsync(cancellationToken);
                    }

                    using var parsed = JsonDocument.Parse(first.ToArray());
                    using var again = JsonDocument.Parse(second.ToArray());
                    var table = parsed.RootElement.GetProperty("qpdf")[1];
                    var stream = table.GetProperty("obj:4 0 R").GetProperty("stream");
                    if (mode == PdfJsonStreamData.Decoded)
                    {
                        await Assert.That(stream.GetProperty("data").GetBytesFromBase64().AsSpan().SequenceEqual(bytes)).IsTrue();
                    }

                    await Assert.That(count).IsEqualTo(table.EnumerateObject().Count() - 1);
                    await Assert.That(stream.TryGetProperty("data", out _)).IsEqualTo(mode != PdfJsonStreamData.None);
                    await Assert.That(JsonElement.DeepEquals(parsed.RootElement, again.RootElement)).IsTrue();
                },
                iter: DocumentSamples);
}
