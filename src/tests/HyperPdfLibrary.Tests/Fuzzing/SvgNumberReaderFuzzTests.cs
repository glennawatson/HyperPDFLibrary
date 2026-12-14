// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the token boundaries of SVG numbers, arc flags and path commands.</summary>
public sealed class SvgNumberReaderFuzzTests
{
    /// <summary>Signs, decimal points and exponents stay with their number. A comma can separate the coordinates.</summary>
    [Test]
    public void PointsStopBeforeTheNextCommand() =>
        Gen.Select(Gen.Byte, Gen.OneOf("+", "-", string.Empty), Gen.OneOf("e-1", "E+1", "e0", string.Empty), Gen.OneOf(" ", " , ", ",", "\t")).Sample(static (digit, sign, exponent, separator) =>
        {
            var number = string.Create(CultureInfo.InvariantCulture, $"{sign}{digit}.5{exponent}");
            var reader = new SvgNumberReader($"{number}{separator}{number}Z");
            var expected = float.Parse(number, CultureInfo.InvariantCulture);
            return reader.TryReadPoint(out var point) && MathF.Abs(point.X - expected) < float.Epsilon && MathF.Abs(point.Y - expected) < float.Epsilon
                && reader.TryReadCommand(out var command) && command == 'Z' && !reader.TryReadCommand(out _);
        });

    /// <summary>Only complete finite numbers are accepted. An incomplete exponent remains unread.</summary>
    [Test]
    public void InvalidTokensDoNotBecomeNumbers() =>
        Gen.OneOf(string.Empty, ".", "+", "-.", "e", "E", ",,1", "1E999", "1E+", "1eX", "1e").Sample(static text =>
        {
            var reader = new SvgNumberReader(text);
            var prefix = text is "1E+" or "1eX" or "1e";
            return reader.TryReadNumber(out var value) == prefix && MathF.Abs(value - (prefix ? 1 : 0)) < float.Epsilon && !reader.TryReadCommand(out _);
        });

    /// <summary>Flags consume one bit each even without whitespace; half a point never succeeds.</summary>
    [Test]
    public void AdjacentFlagsAndIncompletePoints() =>
        Gen.Select(Gen.Bool, Gen.OneOf(string.Empty, "x", "2"), Gen.Bool).Sample(static (flag, suffix, hasCoordinate) =>
        {
            var reader = new SvgNumberReader((flag ? "10" : "01") + suffix);
            var pointReader = new SvgNumberReader(hasCoordinate ? ".1" : string.Empty);
            return reader.TryReadFlag(out var first) && first == flag
                && reader.TryReadFlag(out var second) && second != flag && !reader.TryReadFlag(out _)
                && !pointReader.TryReadPoint(out var point) && point == default;
        });
}
