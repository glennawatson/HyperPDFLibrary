// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks physical lengths against independent double precision conversion factors.</summary>
public sealed class PdfUnitsFuzzTests
{
    /// <summary>The conversion error accepted relative to a length of one point or more.</summary>
    private const double Tolerance = 0.000001;

    /// <summary>A finite converted length must not be lost to overflow in an intermediate product.</summary>
    [Test]
    public void FiniteConversionsMatchPhysicalLengths() =>
        Gen.Select(Gen.OneOf(Gen.Float, Gen.Const(float.MaxValue)), Gen.Enum<PdfUnit>()).Sample(static (input, unit) =>
        {
            const double PointsPerInch = 72;
            const double MillimetersPerInch = 25.4;
            const double CentimetersPerInch = 2.54;
            const double Pica = 12;
            var factor = unit switch
            {
                PdfUnit.Inch => PointsPerInch,
                PdfUnit.Millimeter => PointsPerInch / MillimetersPerInch,
                PdfUnit.Centimeter => PointsPerInch / CentimetersPerInch,
                PdfUnit.Pica => Pica,
                _ => 1D,
            };
            return Close(PdfUnits.FromPoints(input, unit), (float)(input / factor)) && Close(PdfUnits.ToPoints(input, unit), (float)(input * factor));
        });

    /// <summary>Unknown units fail explicitly in either direction.</summary>
    [Test]
    public void UnknownUnitsAreRejected() =>
        Gen.Select(Gen.SByte, Gen.Bool).Sample(static (value, forward) =>
        {
            try
            {
                _ = forward ? PdfUnits.ToPoints(value, (PdfUnit)(-1)) : PdfUnits.FromPoints(value, (PdfUnit)(-1));
                return false;
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return ex.ParamName == "unit";
            }
        });

    /// <summary>Checks that special values agree and ordinary lengths agree within single precision rounding.</summary>
    /// <param name="actual">The converted single precision value.</param>
    /// <param name="expected">The conversion rounded only once.</param>
    /// <returns>Whether the two lengths agree.</returns>
    private static bool Close(float actual, float expected) =>
        float.IsFinite(expected) ? Math.Abs((double)actual - expected) <= Tolerance * Math.Max(1D, Math.Abs(expected)) : actual.CompareTo(expected) == 0;
}
