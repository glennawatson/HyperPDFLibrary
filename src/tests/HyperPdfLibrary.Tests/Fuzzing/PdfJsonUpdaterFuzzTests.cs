// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Json;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks JSON updates, omissions and rejection of unreadable objects.</summary>
public sealed class PdfJsonUpdaterFuzzTests
{
    /// <summary>The number of documents used per property.</summary>
    private const int Samples = 160;

    /// <summary>The object used for update and deletion.</summary>
    private const int TargetObject = 3;

    /// <summary>Sixty nested value arrays plus the four containers in the update envelope reach the limit of 64.</summary>
    private const int MaxValueArrays = 60;

    /// <summary>Gets invalid document, table, object, and stream forms.</summary>
    private static Gen<string> InvalidUpdates { get; } = Gen.OneOf(
    [
        string.Empty, "null", "{}", "{\"qpdf\":0}", "{\"qpdf\":[]}", "{\"qpdf\":[{},false]}",
        Table("false"), Table("{}"), Table("{\"stream\":0}"), Table("{\"stream\":{}}"), Table("{\"stream\":{\"dict\":null}}"),
        Table("{\"stream\":{\"dict\":{}}}"), Table("{\"stream\":{\"dict\":{},\"data\":true}}"),
        Table("{\"stream\":{\"dict\":{},\"data\":\"!\"}}"), Table("{\"value\":\"b:not hex\"}"),
    ]);

    /// <summary>Both entry points report unsupported JSON shapes as invalid data.</summary>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task MalformedUpdatesReportInvalidData(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int, InvalidUpdates)
            .SampleAsync(
                async (value, shape) =>
                {
                    using var document = PdfDocumentReader.Open(DocumentBytes(value), null);
                    var bytes = Encoding.UTF8.GetBytes(shape);
                    await Assert.That(() => PdfJsonUpdater.Apply(document, bytes, cancellationToken)).Throws<InvalidDataException>();
                    await using var source = new MemoryStream(bytes);
                    await Assert.That(async () => await PdfJsonUpdater.ApplyAsync(document, source, cancellationToken)).Throws<InvalidDataException>();
                    await Assert.That(StoreReading.GetObject(document.Objects, new(TargetObject, 0)).AsInteger()).IsEqualTo((long)value);
                },
                iter: Samples);

    /// <summary>Both parsers accept the last allowed level and report the next as malformed JSON.</summary>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task NestingLimitMatchesMalformedJson(CancellationToken cancellationToken) =>
        Gen.Int.SampleAsync(
            async value =>
            {
                using var document = PdfDocumentReader.Open(DocumentBytes(value), null);
                var accepted = NestedUpdate(value, MaxValueArrays);
                await Assert.That(PdfJsonUpdater.Apply(document, accepted, cancellationToken)).IsEqualTo(1);
                await using var source = new MemoryStream(accepted);
                await Assert.That(await PdfJsonUpdater.ApplyAsync(document, source, cancellationToken)).IsEqualTo(1);

                foreach (var invalid in new[] { NestedUpdate(value, MaxValueArrays + 1), "{"u8.ToArray() })
                {
                    var syncError = await Assert.That(() => PdfJsonUpdater.Apply(document, invalid, cancellationToken)).Throws<InvalidDataException>();
                    await using var stream = new MemoryStream(invalid);
                    var asyncError = await Assert.That(async () => await PdfJsonUpdater.ApplyAsync(document, stream, cancellationToken)).Throws<InvalidDataException>();
                    await Assert.That(syncError!.Message).IsEqualTo("The JSON is not valid.");
                    await Assert.That(asyncError!.Message).IsEqualTo(syncError.Message);
                    await Assert.That(syncError.InnerException is JsonException && asyncError.InnerException is JsonException).IsTrue();
                }
            },
            iter: Samples);

    /// <summary>A null body value deletes the object; entries whose names are not references do not count.</summary>
    /// <param name="cancellationToken">Cancels the update.</param>
    [Test]
    public void NullDeletesOnlyNamedObject(CancellationToken cancellationToken) =>
        Gen.Int.Sample(
            value =>
            {
                using var document = PdfDocumentReader.Open(DocumentBytes(value), null);
                var count = PdfJsonUpdater.Apply(document, "{\"qpdf\":[{}, {\"obj:not a ref\":{},\"trailer\":{},\"obj:3 0 R\":{\"value\":null}}]}"u8.ToArray(), cancellationToken);
                return count == 1 && StoreReading.GetObject(document.Objects, new(TargetObject, 0)).IsNull;
            },
            iter: Samples);

    /// <summary>Wraps an object body in an update for object 3.</summary>
    /// <param name="body">The object body.</param>
    /// <returns>The JSON file.</returns>
    private static string Table(string body) => $$"""{"qpdf":[{},{"obj:3 0 R":{{body}}}]}""";

    /// <summary>Builds an update whose value has a specified array depth.</summary>
    /// <param name="value">The innermost integer.</param>
    /// <param name="depth">The number of nested arrays.</param>
    /// <returns>The UTF-8 update.</returns>
    private static byte[] NestedUpdate(int value, int depth) => Encoding.UTF8.GetBytes(
        Table($$"""{"value":{{new string('[', depth)}}{{value.ToString(CultureInfo.InvariantCulture)}}{{new string(']', depth)}}}"""));

    /// <summary>Creates a file with one integer object that can be updated independently.</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The file.</returns>
    private static byte[] DocumentBytes(int value) => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [] /Count 0 >>",
        value.ToString(CultureInfo.InvariantCulture));
}
