// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Syntax;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks token boundaries, nested containers and string handling in encrypted dictionaries.</summary>
public sealed class PdfParserFuzzTests
{
    /// <summary>The file key length in bytes for AES-256.</summary>
    private const int KeyLength = 32;

    /// <summary>The revision with AES-GCM encryption.</summary>
    private const int GcmRevision = 7;

    /// <summary>The number of independent strings per property that opens a document.</summary>
    private const int FileSamples = 16;

    /// <summary>A name longer than the PDF limit is read at full token length but interned at the limit.</summary>
    [Test]
    public void NameTokenBounds() =>
        Gen.Byte.Sample(static extra =>
        {
            var name = new string('a', PdfLimits.MaxNameLength + extra);
            var bytes = Encoding.ASCII.GetBytes($" /{name} [1] << /A 1 >> ");
            var names = new PdfNameTable();
            var parser = PdfParser.ForWindow(bytes, 0, null, names, null);
            var peek = parser.PeekToken();
            var parsed = parser.ParseValue();
            var length = names.GetSpelling(parsed.AsName()).Length;
            return peek == PdfTokenKind.Name && parser.LexemeStart == " /".Length && length == PdfLimits.MaxNameLength
                && parser.ParseValue().AsArray()!.Count == 1 && parser.ParseValue().AsDictionary()!.Count == 1
                && PdfKeywords.Classify(ReadOnlySpan<byte>.Empty) == PdfKeyword.Other;
        });

    /// <summary>An unfinished dictionary entry leaves the enclosing object's terminator for the next token.</summary>
    [Test]
    public void MissingEntryValuePreservesKeyword() =>
        Gen.OneOf(["obj", "endobj", "stream"]).Sample(static word =>
        {
            var bytes = Encoding.ASCII.GetBytes($"<< /A {word} ");
            var parser = new PdfParser(bytes, 0, null, new());
            return parser.ParseValue().AsDictionary()!.Count == 0 && parser.NextToken() == PdfTokenKind.Keyword
                && parser.Keyword == PdfKeywords.Classify(Encoding.ASCII.GetBytes(word));
        });

    /// <summary>Over-depth values consume their own delimiters or end of input, not the enclosing object's following key.</summary>
    [Test]
    public void NestedValuesStopAtLimit() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (dictionary, closed, extra) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var depth = PdfLimits.MaxNesting + extra + 1;
                var open = dictionary ? "<< /A " : "[";
                var close = dictionary ? " >>" : "]";
                var prefix = string.Concat(Enumerable.Repeat(open, depth));
                var suffix = closed ? $"{string.Concat(Enumerable.Repeat(close, depth))} /Count 1 >>" : string.Empty;
                var data = Encoding.ASCII.GetBytes($"<< /A {prefix}[<< /N 1 >>]{suffix}");
                var parser = new PdfParser(data, 0, closed ? document.Objects : null, new());
                var result = parser.ParseValue().AsDictionary()!;
                return result.ContainsKey(KnownName.A) && result.ContainsKey(KnownName.Count) == closed;
            },
            iter: FileSamples);

    /// <summary>Signature contents keep their decoded original bytes; non-signature contents must authenticate.</summary>
    [Test]
    public void SignatureContentsKeepStoredBytes() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (value, hex, signed, owned) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                using var handler = PdfSecurityHandler.CreateNew(new byte[KeyLength], GcmRevision, new(CryptMethod.AesGcm, CryptMethod.AesGcm), 0, true, new(null));
                var contents = hex ? $"<{Convert.ToHexString([value])}>" : "(A\\n)";
                var shape = signed ? "/ByteRange [0 1]" : string.Empty;
                var bytes = Encoding.ASCII.GetBytes($"<< /Contents {contents} {shape} /A (x) >>");
                var parser = new PdfParser(bytes, 0, owned ? document.Objects : null, new(), handler) { EncryptionId = new(1, 0) };
                var dictionary = parser.ParseValue().AsDictionary()!;
                var stored = dictionary.Get(KnownName.Contents).AsStringBytes();
                byte[] expected = hex ? [value] : [(byte)'A', (byte)'\n'];
                return dictionary.Get(KnownName.A).AsStringBytes().IsEmpty && (signed ? stored.SequenceEqual(expected) : stored.IsEmpty);
            },
            iter: FileSamples);

    /// <summary>An authenticated string decrypts using the object's ID; a non-string contents entry is parsed normally.</summary>
    [Test]
    public void EncryptedStringRoundTrip() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var id = new PdfObjectId(1, 0);
            using var handler = PdfSecurityHandler.CreateNew(new byte[KeyLength], GcmRevision, new(CryptMethod.AesGcm, CryptMethod.AesGcm), 0, true, new(null));
            var hex = Convert.ToHexString(handler.EncryptString(id, bytes));
            var data = Encoding.ASCII.GetBytes($"<< /Contents 1 /A <{hex}> >>");
            var parser = new PdfParser(data, 0, null, new(), handler) { EncryptionId = id };
            var result = parser.ParseValue().AsDictionary()!;
            return result.Get(KnownName.Contents).AsInteger() == 1 && result.Get(KnownName.A).AsStringBytes().SequenceEqual(bytes);
        });
}
