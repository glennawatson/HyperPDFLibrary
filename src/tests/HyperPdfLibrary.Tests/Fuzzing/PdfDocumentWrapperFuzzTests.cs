// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a wrapper selects the first encrypted payload, not unrelated files in either file list.</summary>
public sealed class PdfDocumentWrapperFuzzTests
{
    /// <summary>The name used by a file specification with an embedded stream.</summary>
    private const string FileName = "entry.pdf";

    /// <summary>Both file lists can supply a payload, and either embedded stream key can hold its data.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task EmbeddedPayloadOpensWithItsOwnPageTree() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(static async (associated, details, unicode, password) =>
        {
            var bytes = StructureDocuments.Build(string.Empty, string.Empty);
            var mark = details ? "/EP << /Subtype /Example /Version (1) >>" : "/AFRelationship /EncryptedPayload";
            var list = associated ? "/AF [1 << /AFRelationship /Data >> 4 0 R]" : "/Names << /EmbeddedFiles << /Names [(a) 0 (b) 4 0 R] >> >>";
            using var document = StructureDocuments.Open(
                $"/Collection << >> {list}",
                $"<< /F ({FileName}) /Desc (wrapper) {mark} /EF << /{(unicode ? "UF" : "F")} 5 0 R >> >>",
                MiniPdf.Stream("/Type /EmbeddedFile", Encoding.Latin1.GetString(bytes)));
            using var budget = FuzzInputs.Budget();
            var payload = PdfDocumentWrapper.GetEncryptedPayload(document)!;
            await Assert.That(PdfDocumentWrapper.IsWrapperDocument(document)).IsTrue();
            await Assert.That(payload.FileName).IsEqualTo(FileName);
            await Assert.That(payload.CryptographicFilter).IsEqualTo(details ? "Example" : string.Empty);
            await Assert.That(payload.Version).IsEqualTo(details ? "1" : null);
            await Assert.That(payload.Description).IsEqualTo("wrapper");
            var decoded = await payload.GetBytesAsync(budget.Token);
            await Assert.That(decoded.AsSpan().SequenceEqual(bytes)).IsTrue();
            using var opened = await PdfDocumentWrapper.OpenEncryptedPayloadAsync(document, password ? FileName : null, budget.Token);
            await Assert.That(opened.PageCount).IsEqualTo(1);
            await Assert.That(OpensSynchronously(document, bytes)).IsTrue();
        });

    /// <summary>Missing collections, payloads and embedded streams have distinct outcomes.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task MissingPayloadDoesNotOpen() =>
        Gen.Select(Gen.Bool, Gen.Bool).SampleAsync(static async (collection, named) =>
        {
            var list = named ? "/Names << /EmbeddedFiles << /Names [(a) << >>] >> >>" : "/AF [1 << /AFRelationship /Source >>]";
            using var document = StructureDocuments.Open(collection ? $"/Collection << >> {list}" : list);
            using var budget = FuzzInputs.Budget();
            await Assert.That(PdfDocumentWrapper.IsWrapperDocument(document)).IsFalse();
            await Assert.That(() => PdfDocumentWrapper.OpenEncryptedPayload(document, null)).Throws<PdfException>();
            await Assert.That(async () => await PdfDocumentWrapper.OpenEncryptedPayloadAsync(document, null, budget.Token)).Throws<PdfException>();
            using var absent = StructureDocuments.Open("/Collection << >> /AF [<< /EP << >> >>]");
            var payload = PdfDocumentWrapper.GetEncryptedPayload(absent)!;
            await Assert.That(payload.FileName).IsEqualTo(string.Empty);
            await Assert.That(payload.Data).IsNull();
            await Assert.That(await payload.GetBytesAsync(budget.Token)).IsEmpty();
            await Assert.That(ReadBytes(payload)).IsEmpty();
        });

    /// <summary>Reads the embedded stream using the synchronous contract.</summary>
    /// <param name="payload">The file specification.</param>
    /// <returns>The decoded stream bytes.</returns>
    private static byte[] ReadBytes(PdfEncryptedPayload payload) => payload.GetBytes();

    /// <summary>Checks that the synchronous stream and open operations agree with the expected file.</summary>
    /// <param name="document">The wrapper.</param>
    /// <param name="expected">The original payload bytes.</param>
    /// <returns>Whether both operations agree.</returns>
    private static bool OpensSynchronously(PdfDocument document, byte[] expected)
    {
        using var opened = PdfDocumentWrapper.OpenEncryptedPayload(document, null);
        return opened.PageCount == 1 && ReadBytes(PdfDocumentWrapper.GetEncryptedPayload(document)!).AsSpan().SequenceEqual(expected);
    }
}
