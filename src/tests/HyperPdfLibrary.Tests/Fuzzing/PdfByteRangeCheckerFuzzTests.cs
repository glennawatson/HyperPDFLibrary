// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the signed length, revision and omitted field independently of the CMS payload.</summary>
public sealed class PdfByteRangeCheckerFuzzTests
{
    /// <summary>Only the hex field is omitted. The revision end and document coverage account for trailing whitespace separately.</summary>
    [Test]
    public void HexFieldsDetermineTheSignedExtent() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (bytes, padding, leading, trailing) =>
        {
            var prefix = new string('p', padding + 1);
            var hex = $"<{string.Join(' ', bytes.Select(static b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)))}>";
            var start = leading ? 1 : 0;
            var end = prefix.Length + hex.Length + 1;
            var file = Encoding.ASCII.GetBytes($"{prefix}{hex}x{(trailing ? "more" : " \r\n")}");
            long[] range = [start, prefix.Length - start, end - 1, 1];
            PdfRevision[] revisions = [new(0, -1, start, start), new(1, -1, end, end)];
            var result = PdfByteRangeChecker.Check(range, bytes.Length, file, revisions);
            return result.IsValid && result.SignedLength == prefix.Length - start + 1 && result.SignedEnd == end
                && result.RevisionIndex == 1 && result.CoversWholeDocument == (!leading && !trailing)
                && PdfByteRangeChecker.Check(range, bytes.Length + 1, file, []).Status == PdfByteRangeStatus.GapNotContents;
        });

    /// <summary>Pairs are validated before any attempt to read a gap.</summary>
    [Test]
    public void InvalidPairCoordinatesReportTheirCause() =>
        Gen.Byte.Sample(static extra =>
        {
            var file = new byte[extra + 1];
            return Status([]) == PdfByteRangeStatus.Missing && Status([0]) == PdfByteRangeStatus.Malformed
                && Status([-1, 0]) == PdfByteRangeStatus.Malformed && Status([0, -1]) == PdfByteRangeStatus.Malformed
                && Status([0, file.Length + 1]) == PdfByteRangeStatus.OutOfBounds && Status([file.Length, 1]) == PdfByteRangeStatus.OutOfBounds
                && Status([0, 1, 0, 1]) == PdfByteRangeStatus.Overlapping && Status([1, 0, 0, 1]) == PdfByteRangeStatus.OutOfOrder
                && PdfByteRangeChecker.Check([0, 1], PdfByteRangeChecker.MaxContentsLength + 1, file, []).Status == PdfByteRangeStatus.TooLarge;

            PdfByteRangeStatus Status(long[] coordinates) => PdfByteRangeChecker.Check(coordinates, 0, file, []).Status;
        });

    /// <summary>A logical file larger than an array can be checked without reading an oversized signed range or contents gap.</summary>
    [Test]
    public void OversizedRangesAreRejectedBeforeReading() =>
        Gen.Byte.Sample(static extra =>
        {
            var length = (long)Array.MaxLength + extra + 1;
            using var stream = new LengthOnlyStream(length);
            using var source = new StreamPdfByteSource(stream);
            return PdfByteRangeChecker.Check([0, length], 0, source, []).Status == PdfByteRangeStatus.TooLarge
                && PdfByteRangeChecker.Check([0, 0, length, 0], 0, source, []).Status == PdfByteRangeStatus.GapNotContents;
        });

    /// <summary>A gap must be a complete hex string. The end of a valid range need not belong to a known revision.</summary>
    [Test]
    public void OnlyHexStringsCanBeContentsGaps() =>
        Gen.OneOf(string.Empty, "<", "(0>", "<0)", "<q>", "<F>", "<0 0>").Sample(static text =>
        {
            var encoded = Encoding.ASCII.GetBytes(text);
            var check = PdfByteRangeChecker.Check([0, 0, encoded.Length, 0], 1, encoded, [new(1, 0, encoded.Length + 1, encoded.Length + 1)]);
            return (text is "<F>" or "<0 0>")
                ? check.IsValid && check.RevisionIndex == -1 && check.CoversWholeDocument
                : check.Status == PdfByteRangeStatus.GapNotContents;
        });
}
