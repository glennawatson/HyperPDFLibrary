// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lengths, colour channels and the stopping point of transform and point lists.</summary>
public sealed class SvgValuesFuzzTests
{
    /// <summary>Absolute lengths scale linearly, while percentages and em follow their reference length.</summary>
    [Test]
    public void UnitsHaveTheirCssScale() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (number, reference) =>
        {
            const float Pixels = 96;
            const float Points = 72;
            const float Pica = 16;
            const float Millimetres = 25.4F;
            const float Centimetres = 2.54F;
            const float Percent = 100;
            const float Tolerance = 0.01F;
            foreach (var unit in new[] { string.Empty, "px", "pt", "pc", "mm", "cm", "in", "%", "em" })
            {
                var scale = unit switch
                {
                    "pt" => Pixels / Points, "pc" => Pica, "mm" => Pixels / Millimetres, "cm" => Pixels / Centimetres,
                    "in" => Pixels, "%" => reference / Percent, "em" => reference, _ => 1F,
                };
                if (!SvgValues.TryReadLength(string.Create(CultureInfo.InvariantCulture, $"{number}{unit}"), reference, reference, out var actual) || Math.Abs(actual - (number * scale)) > Tolerance)
                {
                    return false;
                }
            }

            return !SvgValues.TryReadLength("3e38in", reference, reference, out _);
        });

    /// <summary>Unknown suffixes and non-finite numbers are not usable lengths.</summary>
    [Test]
    public void InvalidLengthsAreRefused() =>
        Gen.OneOf(null, " ", "abc", "1e999", "1pxx", "1mx", "1pz", "1m", "1cz", "1iz", "1ez", "1xx", "1xp", "1xe", "1xi", "1x%", "1x", "1zm", "1zn", "1zt", "1zc").Sample(static token =>
            !SvgValues.TryReadLength(token, 1, 1, out _));

    /// <summary>Equivalent hex and RGB spellings have equal channels; invalid channels never yield NaN paint.</summary>
    [Test]
    public void ColoursDescribeFiniteChannels() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (red, green, blue) =>
        {
            var hex = $"#{red:X2}{green:X2}{blue:X2}";
            var rgb = string.Create(CultureInfo.InvariantCulture, $"RGB({red},{green},{blue})");
            const float Tolerance = 0.000001F;
            return SvgValues.TryReadColor(hex, out var a) && SvgValues.TryReadColor(rgb, out var b) && Vector3.Distance(a, b) < Tolerance
                && SvgValues.TryReadColor("rgb(100%,0%,0%)", out var percent) && SvgValues.TryReadColor("#F00", out var shortHex)
                && SvgValues.TryReadColor("Red", out var named) && percent == shortHex && named == percent;
        });

    /// <summary>Invalid hex, names, parentheses and numeric channels cannot select a colour.</summary>
    [Test]
    public void BrokenColoursAreRefused() =>
        Gen.OneOf("#f", "#xyz", "none", "rgb(0,0,0", "rgb(0,0)", "rgb(0,no,0)", "rgb(0,NaN,0)", "rgb(0,1e999%,0)").Sample(static text => !SvgValues.TryReadColor(text, out _));

    /// <summary>Malformed transform functions leave preceding functions intact; a number list stops before its first invalid token.</summary>
    [Test]
    public void MalformedTransformDoesNotApplyAPartialStep()
    {
        Gen.Select(Gen.Byte, Gen.OneOf("other()", "scale)1(", "(1)", "matrix(1)", "matrix(1 0 0 1 0 0 7)", "translate(3 bad)", "scale(1,,2)", "rotate(1 2)", "skewX()", "skewY(1 2)")).Sample(Check);

        static bool Check(byte x, string bad)
        {
            var values = SvgValues.ReadNumberList(string.Create(CultureInfo.InvariantCulture, $"{x},1,,2"));
            return !SvgValues.TryReadTransform(string.Create(CultureInfo.InvariantCulture, $"translate({x}) {bad}"), out var partial)
                && partial == Matrix3x2.CreateTranslation(x, 0) && values.SequenceEqual(new float[] { x, 1 })
                && SvgValues.ReadNumberList(null).Count == 0;
        }
    }

    /// <summary>Rotation about the origin and about a centre, scale on one or two axes, skew and matrix forms compose in order.</summary>
    [Test]
    public void EquivalentTransformsMapAPointToTheSamePlace() =>
        Gen.Byte.Sample(static x =>
        {
            var point = new Vector2(x, 1);
            var text = string.Create(CultureInfo.InvariantCulture, $"translate({x},1) rotate(0) rotate(0 {x} 1) scale(1) scale(1 1) skewX(0) skewY(0) matrix(1 0 0 1 0 0)");
            return SvgValues.TryReadTransform(text, out var transform) && Vector2.Transform(point, transform) == point + new Vector2(x, 1)
                && SvgValues.TryReadTransform(null, out var empty) && empty == Matrix3x2.Identity;
        });
}
