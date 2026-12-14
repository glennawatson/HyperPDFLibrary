// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which source ranges need a ToUnicode repair, without treating text in comments or destination strings as another range.</summary>
public sealed class PdfAConversionBfRangesFuzzTests
{
    /// <summary>An extra trailing byte crosses a block even when every digit of the shorter endpoint matches.</summary>
    [Test]
    public void LongerUpperEndpointCrossesABlock() =>
        Gen.Byte.Sample(static value => PdfAConversionBfRanges.HasCrossingRange(Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"1 beginbfrange <{value:X2}> <{value:X2}00> <00> endbfrange"))));

    /// <summary>Only the final byte may grow, and source codes must be the same length.</summary>
    [Test]
    public void CompareSourceRangesIgnoringDestinationsAndComments() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Bool, Gen.Bool, Gen.OneOf("[<FF><00>]", "<FEFF>", "[]", string.Empty))
            .Sample(static (high, start, end, cross, shorten, destination) =>
            {
                var prefix = high.ToString("x2", CultureInfo.InvariantCulture);
                var higher = (byte)(high ^ 1);
                var endPrefix = shorten ? string.Empty : prefix;
                if (cross && !shorten)
                {
                    endPrefix = higher.ToString("X2", CultureInfo.InvariantCulture);
                }

                var range = string.Create(CultureInfo.InvariantCulture, $"<{prefix} {start:X2}> <{endPrefix}{end:x2}> {destination}");
                var bytes = Encoding.ASCII.GetBytes($"% beginbfrange <FFFF> <0000> endbfrange\n(beginbfrange <FF> <00>) /beginbfrange 1 beginbfrange {range} endbfrange");
                return PdfAConversionBfRanges.HasCrossingRange(bytes) == (cross || shorten || start > end);
            });
}
