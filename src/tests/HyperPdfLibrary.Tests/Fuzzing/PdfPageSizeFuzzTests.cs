// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named paper sizes against the physical dimensions and units that define them.</summary>
public sealed class PdfPageSizeFuzzTests
{
    /// <summary>The largest rounding difference when cutting a sheet in half to whole millimetres.</summary>
    private const float MillimeterTolerance = 0.51F;

    /// <summary>Cutting an ISO A or B sheet across its long side yields the next size in its series.</summary>
    [Test]
    public void IsoSheetsHalveInOrder() =>
        Gen.Bool.Sample(static useSeriesB =>
        {
            PdfPageSize[] sheets = useSeriesB
                ? [PdfPageSize.B4, PdfPageSize.B5, PdfPageSize.B6]
                : [PdfPageSize.A0, PdfPageSize.A1, PdfPageSize.A2, PdfPageSize.A3, PdfPageSize.A4, PdfPageSize.A5, PdfPageSize.A6, PdfPageSize.A7, PdfPageSize.A8];
            const float Half = 0.5F;
            for (var i = 1; i < sheets.Length; i++)
            {
                var previous = sheets[i - 1];
                var current = sheets[i];
                if (MathF.Abs(current.Height - previous.Width) >= float.Epsilon || MathF.Abs(PdfUnits.FromPoints(current.Width - (previous.Height * Half), PdfUnit.Millimeter)) > MillimeterTolerance)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Expressing a named sheet in inches or millimetres and converting back preserves both dimensions.</summary>
    [Test]
    public void AmericanSheetsKeepPhysicalDimensions() =>
        Gen.Select(Gen.OneOf(PdfPageSize.Letter, PdfPageSize.Legal, PdfPageSize.Tabloid, PdfPageSize.Executive, PdfPageSize.Statement), Gen.Bool).Sample(static (sheet, inches) =>
        {
            var unit = inches ? PdfUnit.Inch : PdfUnit.Millimeter;
            var width = PdfUnits.FromPoints(sheet.Width, unit);
            var height = PdfUnits.FromPoints(sheet.Height, unit);
            var result = inches ? PdfPageSize.FromInches(width, height) : PdfPageSize.FromMillimeters(width, height);
            const float Tolerance = 0.001F;
            return width > 0 && height > width && MathF.Abs(result.Width - sheet.Width) < Tolerance && MathF.Abs(result.Height - sheet.Height) < Tolerance;
        });
}
