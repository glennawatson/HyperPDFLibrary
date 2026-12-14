// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks shading types, coordinates, extension flags and the ends of the sampled colour ramp.</summary>
public sealed class PostScriptShadingsFuzzTests
{
    /// <summary>A linear RGB ramp, red at zero and blue at one.</summary>
    private const string Ramp = "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>";

    /// <summary>Axial and radial gradients serialize their own coordinates and sampled RGB endpoints.</summary>
    [Test]
    public void GradientDictionaryKeepsGeometryAndRamp() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (radius, radial, first, last, explicitDomain) =>
        {
            var coordinates = radial ? $"0 0 0 1 1 {radius}" : $"0 0 {radius} 1";
            var kind = radial ? "3" : "2";
            var extension = $"[{(first ? "true" : "false")} {(last ? "true" : "false")}]";
            var domain = explicitDomain ? "/Domain [0 1]" : string.Empty;
            var shading = Parse(kind, $"/Coords [{coordinates}] /Extend {extension} {domain} {Ramp}");
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var written = PostScriptShadings.TryWrite(new(output), shading);
            var text = output.ToString();
            return written && text.Contains($"/ShadingType {kind} /ColorSpace /DeviceRGB /Coords [ {coordinates} ]", StringComparison.Ordinal)
                && text.Contains($"[ {extension[1..^1]} ]", StringComparison.Ordinal)
                && text.Contains("<FF0000", StringComparison.Ordinal) && text.EndsWith("0000FF>\n>> >> shfill\n", StringComparison.Ordinal);
        });

    /// <summary>Only gradients with enough coordinates and a function emit a shading.</summary>
    [Test]
    public void UnsupportedOrIncompleteGradientWritesNothing() =>
        Gen.Select(Gen.OneOf("1", "2", "3"), Gen.OneOf(string.Empty, "/Coords []", "/Coords [0 0 1 1]"), Gen.Bool).Sample(static (type, coords, function) =>
        {
            var shading = Parse(type, $"{coords} {(function ? Ramp : string.Empty)}");
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var result = PostScriptShadings.TryWrite(new(output), shading);
            var supported = type == "2" && function && coords == "/Coords [0 0 1 1]";
            return result == supported && (output.GetStringBuilder().Length > 0) == supported;
        });

    /// <summary>Parses a DeviceRGB shading in PDF syntax.</summary>
    /// <param name="type">The shading type number.</param>
    /// <param name="entries">Its extra dictionary entries.</param>
    /// <returns>The shading.</returns>
    internal static PdfShading Parse(string type, string entries)
    {
        var bytes = Encoding.ASCII.GetBytes($"<< /ShadingType {type} /ColorSpace /DeviceRGB {entries} >>");
        var parser = new PdfParser(bytes, 0, null, new());
        return PdfShading.Parse(parser.ParseValue(), null)!;
    }
}
