// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Forms;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks generated gradient pattern coordinates, colour conversion and endpoints at very large finite scales.</summary>
public sealed class PdfPageContentGradientWriterFuzzTests
{
    /// <summary>The parameter count in an axial shading.</summary>
    private const int AxialCoordinates = 4;

    /// <summary>The parameter count in a radial shading.</summary>
    private const int RadialCoordinates = 6;

    /// <summary>The number of colours in a device RGB triple.</summary>
    private const int Channels = 3;

    /// <summary>The ratio between a diameter and its radius.</summary>
    private const int PenDiameter = 2;

    /// <summary>Device samples are converted to nonnegative RGB channels, with grey used when colour components are incomplete.</summary>
    [Test]
    public void ShadingColoursClampEachChannel() =>
        Gen.Select(Gen.SByte, Gen.Bool).Sample(static (sample, dark) =>
        {
            var channel = sample / (float)sbyte.MaxValue;
            var bounded = Math.Clamp(channel, 0, 1);
            var k = dark ? 1 : 0;
            var black = 1 - k;
            var values = new PdfArray(null);
            PdfPageContentGradientWriter.AddRgb(values, PdfPaint.FromRgb(channel, 1, 0));
            PdfPageContentGradientWriter.AddRgb(values, PdfPaint.FromCmyk(channel, 1, 0, k));
            PdfPageContentGradientWriter.AddRgb(values, new(KnownName.DeviceRGB, [channel], default));
            PdfPageContentGradientWriter.AddRgb(values, new(KnownName.DeviceCMYK, [], default));
            float[] expected = [bounded, 1, 0, (1 - bounded) * black, 0, black, bounded, bounded, bounded, 0, 0, 0];
            var actual = new float[expected.Length];
            return values.ReadNumbers(actual) == expected.Length && expected.AsSpan().SequenceEqual(actual);
        });

    /// <summary>A radial radius remains finite even when squaring the width would overflow. Axial angles are periodic.</summary>
    [Test]
    public void ShadingCoordinatesAndFunctionSurviveLargeInputs() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (radial, huge, seed) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var page = PdfPageContentReader.Read(doc, 0);
            var size = huge ? float.MaxValue : seed + 1;
            var angle = huge ? float.MaxValue : seed;
            var paint = PdfPaint.FromRgb24((uint)seed);
            var gradient = radial ? PdfGradient.Radial(paint, PdfPaint.Black) : PdfGradient.Linear(paint, PdfPaint.Black, angle);
            var item = new PdfPathObject { OriginalBounds = new(0, 0, size, 0) };
            var builder = default(PdfContentBuilder);
            try
            {
                item.SetGradientFill(gradient);
                PdfPageContentWriter.WritePaints(page, ref builder, item);
                var pattern = page.Generated.Single().Value.AsDictionary()!;
                var shading = pattern.GetDictionary(doc.Objects.Names.Intern("Shading"))!;
                var function = shading.GetDictionary(KnownName.Function)!;
                var coords = shading.GetArray(KnownName.Coords)!;
                if (coords.Count != (radial ? RadialCoordinates : AxialCoordinates) || function.GetArray(KnownName.C0)?.Count != Channels || function.GetArray(KnownName.C1)?.Count != Channels)
                {
                    return false;
                }

                for (var i = 0; i < coords.Count; i++)
                {
                    if (!double.IsFinite(coords.GetNumber(i)))
                    {
                        return false;
                    }
                }

                return !radial || Math.Abs(coords.GetNumber(RadialCoordinates - 1) - (size / PenDiameter)) <= 0;
            }
            finally
            {
                builder.Dispose();
            }
        });
}
