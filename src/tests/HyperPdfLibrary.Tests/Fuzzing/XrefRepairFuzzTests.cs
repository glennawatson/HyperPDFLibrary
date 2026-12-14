// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how damaged-file recovery identifies object headers, stream boundaries and replacement objects.</summary>
public sealed class XrefRepairFuzzTests
{
    /// <summary>The token that follows the stream data.</summary>
    private const string EndStream = "endstream";

    /// <summary>A suffix of a word is not the stream keyword even at the end of the search range.</summary>
    [Test]
    public void KeywordSearchMayExhaustTheRegion() =>
        Gen.Select(Gen.OneOf("upstream", "stream", "obj"), Gen.Byte).Sample(static (word, padding) =>
        {
            var prefix = new string(' ', padding);
            using var source = new MemoryPdfByteSource(Encoding.ASCII.GetBytes(prefix + word));
            return XrefRepair.SkipStreamBody(source, padding) == padding;
        });

    /// <summary>When a later plain object exists, an older compressed copy must not displace it.</summary>
    [Test]
    public void LaterObjectWins() =>
        Gen.Select(Gen.Int[-1, 1], Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (number, plainOffset, streamOffset, plain) =>
        {
            var table = new XrefTable();
            if (plain && number > 0)
            {
                table.Set(number, XrefEntryType.InFile, plainOffset, 0);
            }

            XrefRepair.AddCompressed(table, number, 1, 0, streamOffset);
            if (number <= 0)
            {
                return table.GetType(number) == XrefEntryType.Free;
            }

            return table.GetType(number) == (plain && plainOffset >= streamOffset ? XrefEntryType.InFile : XrefEntryType.Compressed);
        });

    /// <summary>Names with the same prefix are not the length key. An indirect length is not the stream's byte count.</summary>
    [Test]
    public void OnlyADirectLengthNamesTheByteCount() =>
        Gen.Select(Gen.Byte, Gen.OneOf(string.Empty, " 0 R", " /Next 1", "x"), Gen.OneOf("/Length ", "/LengthLong 1 /Length ", "/Length9 ", "/Length")).Sample(static (count, suffix, key) =>
        {
            var bytes = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<< /Nested [<< /Length 1 >>] /Hint (/Length 1) {key}{count}{suffix} >>"));
            using var source = new MemoryPdfByteSource(bytes);
            var valid = key.EndsWith("/Length ", StringComparison.Ordinal) && suffix is "" or " /Next 1";
            return XrefRepair.ReadDirectLength(source, 0, bytes.Length) == (valid ? count : -1)
                && XrefRepair.ReadDirectLength(source, 0, PdfLimits.MaxObjectWindow + 1L) == -1;
        });

    /// <summary>A stream can have a damaged length, no end marker, or an earlier copy of the marker in its binary data.</summary>
    [Test]
    public void StreamBoundaryPrefersTheDeclaredEnd() =>
        Gen.Select(Gen.OneOf(" ", "\n", "\r", "\r\n"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (space, declared, closed, prefix) =>
        {
            const string body = "binary endstream bytes";
            var head = declared ? string.Create(CultureInfo.InvariantCulture, $"<< /Length {body.Length} >>") : "<< >>";
            var noise = prefix ? "upstream streaming " : string.Empty;
            var text = $"{head}{noise} stream{space}{body}{(closed ? "\nendstream" : string.Empty)}";
            using var source = new MemoryPdfByteSource(Encoding.ASCII.GetBytes(text));
            var marker = declared && closed ? text.LastIndexOf(EndStream, StringComparison.Ordinal) : text.IndexOf(EndStream, StringComparison.Ordinal);
            return XrefRepair.SkipStreamBody(source, 0) == marker + EndStream.Length;
        });

    /// <summary>The recovery scan accepts a bounded, nonzero object number only after a token boundary or at the start of the file.</summary>
    [Test]
    public void BackwardsHeadersRequireTwoNumbersAndATokenBoundary() =>
        Gen.Select(Gen.OneOf("1 0 ", "1\t1 ", "0 1 ", "1 -1 ", "missing 0 ", "9999999999999 0 ", "0 "), Gen.OneOf(string.Empty, "x", "/"), Gen.Bool).Sample(static (header, prefix, atStart) =>
        {
            var bytes = Encoding.ASCII.GetBytes(prefix + header);
            var found = XrefRepair.TryReadHeaderBackwards(bytes, atStart, out var number, out var generation, out var start);
            var expected = header.StartsWith('1') && !header.Contains('-') && (prefix == "/" || (prefix.Length == 0 && atStart));
            return found == expected && (!found || (start == prefix.Length && number == 1 && generation == (header.Contains('\t') ? 1 : 0)));
        });
}
