// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the PDF/A scanner joins page content and ignores streams its reference reader cannot decode.</summary>
public sealed class PdfAContentScanFuzzTests
{
    /// <summary>A stream without filters.</summary>
    private const string Plain = "absent";

    /// <summary>A single ASCII hex filter in an array.</summary>
    private const string HexArray = "array";

    /// <summary>A closed source cannot produce a readable content stream.</summary>
    [Test]
    public void ClosedSourceFailsDecoding() =>
        Gen.Byte.Sample(static value =>
        {
            var buffer = default(PooledBuffer);
            using var budget = FuzzInputs.Budget();
            try
            {
                return !PdfAContentScan.TryDecode(PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(value)), ref buffer, new(), budget.Token);
            }
            finally
            {
                buffer.Dispose();
            }
        });

    /// <summary>Ignored array entries do not create separators. A stream with an unreadable filter contributes no bytes but still occupies a stream position.</summary>
    [Test]
    public void ContentArraySeparatorsBelongOnlyToStreams() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool, Gen.OneOf(Plain, "single", HexArray, "mixed")).Sample(static (bytes, array, invalid, filter) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var properties = new PdfDictionary(doc.Objects);
            if (filter == "single")
            {
                properties.Set(KnownName.Filter, PdfValue.FromName(KnownName.DCTDecode));
            }
            else if (filter != Plain)
            {
                var entries = new PdfArray(doc.Objects, [PdfValue.FromName(KnownName.ASCIIHexDecode)]);
                if (filter == "mixed")
                {
                    entries.Add(PdfValue.FromName(KnownName.DCTDecode));
                }

                properties.Set(KnownName.Filter, PdfValue.FromArray(entries));
            }

            var source = filter == HexArray ? System.Text.Encoding.ASCII.GetBytes($"{Convert.ToHexString(bytes)}>") : bytes;
            var stream = PdfValue.FromStream(new(properties, source));
            var input = array ? PdfValue.FromArray(new(doc.Objects, [PdfValue.Null, stream, PdfValue.Null, stream])) : stream;
            var decoded = filter is HexArray or Plain ? bytes : Array.Empty<byte>();
            var expected = array ? [.. decoded, (byte)'\r', .. decoded] : decoded;
            var buffer = default(PooledBuffer);
            using var budget = FuzzInputs.Budget();
            try
            {
                var ok = PdfAContentScan.TryDecode(invalid ? PdfValue.Null : input, ref buffer, new(), budget.Token);
                return ok != invalid && buffer.WrittenSpan.SequenceEqual(invalid ? [] : expected);
            }
            finally
            {
                buffer.Dispose();
            }
        });

    /// <summary>Unknown operators starting with I make veraPDF treat the whole stream as unparseable. Other unknown operators remain reportable.</summary>
    [Test]
    public void UnparseableKeywordsDiscardEarlierOperators() =>
        Gen.Select(Gen.OneOf("Impossible", "bogus"), Gen.Bool).Sample(static (word, repeat) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
            var state = new PdfAContentState(default, PdfAGraphicsSnapshot.Initial, "operators");
            var data = System.Text.Encoding.ASCII.GetBytes($"{string.Concat(Enumerable.Repeat("q Q ", FuzzInputs.MaximumBytes))}q {word}");
            var stream = new PdfStream(new(doc.Objects), data);
            PdfAContentScan.Scan(walk, PdfValue.FromStream(stream), stream, state);
            if (repeat)
            {
                PdfAContentScan.Scan(walk, PdfValue.FromStream(stream), stream, state);
            }

            return state.Saved.Count == (word == "bogus" ? 1 : 0) && walk.Depth == 0;
        });
}
