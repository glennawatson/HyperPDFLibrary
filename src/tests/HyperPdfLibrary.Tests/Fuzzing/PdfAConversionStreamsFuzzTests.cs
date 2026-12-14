// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperCodecs.Compression;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that replacing LZW compression keeps decoded bytes and the parameters of any following image codec.</summary>
public sealed class PdfAConversionStreamsFuzzTests
{
    /// <summary>Even a document without open options must reject a chain the decoder could not complete.</summary>
    [Test]
    public void PartialDecodingIsNotAConversionResult() =>
        Gen.Bool.Sample(static tooMany =>
        {
            using var doc = PdfAXrefSectionsFuzzTests.Open(string.Empty);
            var count = tooMany ? PdfLimits.MaxFilters + 1 : 1;
            var chain = new PdfArray(doc.Objects);
            for (var i = 0; i < count; i++)
            {
                chain.Add(PdfValue.FromName(KnownName.ASCIIHexDecode));
            }

            var stream = new PdfStream(new(doc.Objects), []);
            stream.Dictionary.Set(KnownName.Filter, PdfValue.FromArray(chain));
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var buffer = default(PooledBuffer);
            try
            {
                return PdfAConversionStreams.Decode(session, stream, ref buffer) == PdfImageCodec.None && !tooMany && buffer.Length == 0;
            }
            catch (InvalidDataException)
            {
                return tooMany;
            }
            finally
            {
                buffer.Dispose();
            }
        });

    /// <summary>Conversion refuses damaged LZW data instead of writing a shortened replacement. Other unsupported streams stay untouched.</summary>
    [Test]
    public void UnsupportedStreamsAreNotRewritten() =>
        Gen.Select(Gen.OneOf("/F (file)", "/FFilter /FlateDecode", "/FDecodeParms << >>"), Gen.Bool).Sample(static (external, early) =>
        {
            var page = ConformancePdf.Page();
            byte[] damaged = [byte.MaxValue];
            var bad = page.AddStream("/Filter [/LZWDecode /BadFilter]", damaged);
            var elsewhere = page.AddStream(external, string.Empty);
            var crypt = page.AddStream("/Filter /Crypt", string.Empty);
            var image = page.AddStream("/Filter /JPXDecode", string.Empty);
            var others = Enumerable.Range(0, sbyte.MaxValue).Select(i => string.Create(CultureInfo.InvariantCulture, $"{page.AddObject(i.ToString(CultureInfo.InvariantCulture))} 0 R"));
            page.CatalogEntries = string.Create(CultureInfo.InvariantCulture, $"/K [{bad} 0 R {elsewhere} 0 R {crypt} 0 R {image} 0 R {string.Join(' ', others)}]");
            var bytes = page.ToBytes();
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, early ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, bytes, budget.Token);
            PdfAConversionStreams.Apply(session);
            var original = doc.Catalog.GetArray(KnownName.K)!.Get(0).AsStream()!;
            return session.HasProblems && session.GetChanges().Length == 0 && original.CopyRawData() is [byte.MaxValue]
                && session.GetProblems().Any(static note => note.Description.Contains("without LZW", StringComparison.Ordinal));
        });

    /// <summary>One input may contain an ordinary stream or the compressed image bytes that a terminal codec receives.</summary>
    [Test]
    public void RemovingLzwPreservesThePayload() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf("none", "DCTDecode", "JPXDecode", "JBIG2Decode", "CCITTFaxDecode"), Gen.Bool, Gen.Bool)
            .Sample(static (payload, codec, abbreviated, parameters) =>
            {
                using var budget = FuzzInputs.Budget();
                var encoded = default(PooledBuffer);
                try
                {
                    PdfLzw.EncodeTo(payload, ref encoded, 1, budget.Token);
                    var page = ConformancePdf.Page();
                    var name = abbreviated ? "LZW" : "LZWDecode";
                    var filter = codec == "none" ? $"/{name}" : $"[/{name} /{codec}]";
                    var parms = parameters ? "/DecodeParms [null << /Columns 1 >>]" : string.Empty;
                    var number = page.AddStream($"/Filter {filter} {parms}", encoded.ToArray());
                    page.CatalogEntries = string.Create(CultureInfo.InvariantCulture, $"/K {number} 0 R");
                    var bytes = page.ToBytes();
                    using var doc = PdfDocumentReader.Open(bytes, null);
                    var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, bytes, budget.Token);
                    PdfAConversionStreams.Apply(session);
                    var stream = doc.Objects.Catalog.GetStream(KnownName.K)!;
                    var image = codec != "none";
                    var actual = image ? stream.CopyRawData() : stream.DecodeToArray(budget.Token);
                    return !session.HasProblems && session.GetChanges().Length == 1 && actual.AsSpan().SequenceEqual(payload)
                        && session.Store.Names.GetString(stream.Dictionary.GetName(KnownName.Filter)) == (image ? codec : "FlateDecode")
                        && stream.Dictionary.ContainsKey(KnownName.DecodeParms) == (parameters && image);
                }
                finally
                {
                    encoded.Dispose();
                }
            });
}
