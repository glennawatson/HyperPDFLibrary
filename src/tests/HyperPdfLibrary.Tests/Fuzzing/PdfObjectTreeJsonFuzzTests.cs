// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both JSON writers against the actual PDF values, without expanding references.</summary>
public sealed class PdfObjectTreeJsonFuzzTests
{
    /// <summary>A name long enough to require the larger output buffer.</summary>
    private const int LongNameLength = 300;

    /// <summary>The index of the stream following the catalog and pages.</summary>
    private const int StreamIndex = 2;

    /// <summary>The property holding an indirect object's serialized value.</summary>
    private const string ObjectValue = "value";

    /// <summary>Binary strings and filter names keep their format with either layout, on both writers.</summary>
    /// <returns>The generated comparisons.</returns>
    [Test]
    public Task JsonDescribesValuesAndFilterOrder() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.OneOf(string.Empty, "/Filter /ASCIIHexDecode", "/Filter [/ASCIIHexDecode]")).SampleAsync(static async (length, indent, filter) =>
        {
            var name = new string('N', LongNameLength + length);
            var cap = length;
            const string data = "414243>";
            var file = MiniPdf.Build(
                $"<< /Type /Catalog /Pages 2 0 R /{name} /{name} /#FF /#FF /Values [true null 1.25 (hello) <00ff>] >>",
                "<< /Type /Pages /Count 0 /Kids [] >>",
                MiniPdf.Stream(filter, data),
                "null");
            using var document = PdfDocumentReader.Open(file, null);

            // The reader caps names from disk; callers can also supply longer byte names in memory.
            var key = document.Objects.Names.Intern(Encoding.ASCII.GetBytes(name));
            document.Catalog.Set(key, PdfValue.FromName(key));
            using var budget = FuzzInputs.Budget();
            var options = new PdfObjectTreeJsonOptions { Indented = indent, MaxDecodedBytes = cap };
            await using var output = new MemoryStream();
            await PdfObjectTreeJson.WriteAsync(document, output, options, budget.Token);
            var bytes = output.ToArray();
            await Assert.That(bytes.AsSpan().SequenceEqual(Write(document, options, budget.Token))).IsTrue();
            using var json = JsonDocument.Parse(bytes);
            var objects = json.RootElement.GetProperty("objects");
            var catalog = objects[0].GetProperty(ObjectValue);
            await Assert.That(catalog.GetProperty(name).GetString()).IsEqualTo($"/{name}");
            await Assert.That(catalog.GetProperty("\uFFFD").GetString()).IsEqualTo("/\uFFFD");
            await Assert.That(catalog.GetProperty("Pages").GetProperty("ref").GetString()).IsEqualTo("2 0");
            var values = catalog.GetProperty("Values");
            await Assert.That(values[0].GetBoolean()).IsTrue();
            await Assert.That(values[1].ValueKind).IsEqualTo(JsonValueKind.Null);
            await Assert.That(values.EnumerateArray().Last().GetProperty("hex").GetString()).IsEqualTo("00FF");
            var description = objects[StreamIndex].GetProperty(ObjectValue).GetProperty("stream");
            var filtered = filter.Length != 0;
            await Assert.That(description.GetProperty("rawLength").GetInt32()).IsEqualTo(data.Length);
            await Assert.That(description.GetProperty("filters").GetArrayLength()).IsEqualTo(filtered ? 1 : 0);
            await Assert.That(description.TryGetProperty("decoded", out var decoded)).IsEqualTo(cap != 0);
            if (cap != 0)
            {
                var expected = filtered ? "ABC"u8.ToArray() : "414243>"u8.ToArray();
                await Assert.That(decoded.GetBytesFromBase64().AsSpan().SequenceEqual(expected.AsSpan(0, Math.Min(cap, expected.Length)))).IsTrue();
            }
        });

    /// <summary>A deep in-memory tree ends at the documented limit instead of recursing forever.</summary>
    [Test]
    public void DeepValuesAreExplicitlyTruncated() =>
        Gen.Bool.Sample(static useDictionary =>
        {
            using var document = PdfDocumentReader.Open(WriterControlSamples.ContentPage(), null);
            var key = document.Objects.Names.Intern("Deep"u8);
            var value = PdfValue.FromBoolean(true);
            for (var i = 0; i <= PdfReadLimits.MaxNesting; i++)
            {
                if (useDictionary)
                {
                    var dictionary = new PdfDictionary(document.Objects);
                    dictionary.Set(key, value);
                    value = PdfValue.FromDictionary(dictionary);
                }
                else
                {
                    var array = new PdfArray(document.Objects);
                    array.Add(value);
                    value = PdfValue.FromArray(array);
                }
            }

            document.Catalog.Set(key, value);
            using var budget = FuzzInputs.Budget();
            var json = Encoding.UTF8.GetString(Write(document, new() { Indented = false }, budget.Token));
            var prefix = string.Concat(Enumerable.Repeat(useDictionary ? "{\"Deep\":" : "[", PdfReadLimits.MaxNesting));
            var suffix = new string(useDictionary ? '}' : ']', PdfReadLimits.MaxNesting);
            return json.Contains($"\"Deep\":{prefix}{{\"truncated\":true}}{suffix}", StringComparison.Ordinal);
        });

    /// <summary>Writes the synchronous projection for a byte-for-byte comparison.</summary>
    /// <param name="document">The source document.</param>
    /// <param name="options">The same options as the asynchronous writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The JSON bytes.</returns>
    private static byte[] Write(PdfDocument document, PdfObjectTreeJsonOptions options, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        PdfObjectTreeJson.Write(document, stream, options, cancellationToken);
        return stream.ToArray();
    }
}
