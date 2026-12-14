// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks xref links and identifiers read directly from trailer bytes.</summary>
public sealed class PdfATrailerEntriesFuzzTests
{
    /// <summary>A broken or incomplete identifier stops at the last readable string.</summary>
    [Test]
    public void IncompleteIdentifierRetainsItsReadablePrefix() =>
        Gen.Select(Gen.Byte, Gen.OneOf(string.Empty, "[", "<<", ">>")).Sample(static (value, ending) =>
        {
            var bytes = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<< /ID [<{value:X2}> {ending}"));
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(bytes, 0, buffer);
            return PdfATrailerEntries.Read(ref reader, 0, false, new()).Identifier is [var actual] && actual == value;
        });

    /// <summary>Offsets must be direct integers. An identifier array joins all top-level string bytes and skips nested values.</summary>
    [Test]
    public void TrailerLinksAndIdentifiersAreReadAsWritten() =>
        Gen.Select(Gen.UShort, Gen.OneOf("direct", "reference", "string"), Gen.Bool, FuzzInputs.Bytes, Gen.Bool).Sample(static (offset, kind, array, id, stream) =>
        {
            var previous = kind switch { "direct" => offset.ToString(CultureInfo.InvariantCulture), "reference" => "1 0 R", _ => "(indirect)" };
            var identifier = array ? $"[(A) [1 (skip)] <{Convert.ToHexString(id)}>]" : "(not an array)";
            var input = Encoding.ASCII.GetBytes($"<< /Prev {previous} /XRefStm 1 /Other << /K false >> /ID {identifier} >>");
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(input, 0, buffer);
            var scratch = new PdfAObjectFindings();
            var section = PdfATrailerEntries.Read(ref reader, offset, stream, scratch);
            byte[] expected = [(byte)'A', .. id];
            return section.Offset == offset && section.IsStream == stream && section.Previous == (kind == "direct" ? offset : (long?)null) && section.Hybrid == 1 && scratch.Count == 0
                && (array ? section.Identifier is { } bytes && bytes.AsSpan().SequenceEqual(expected) : section.Identifier is null);
        });
}
