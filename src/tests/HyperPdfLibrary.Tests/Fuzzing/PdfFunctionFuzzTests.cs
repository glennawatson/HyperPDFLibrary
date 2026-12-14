// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Graphics.Functions;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Syntax;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF function composition and rejection before a shading or transfer table draws.</summary>
public sealed class PdfFunctionFuzzTests
{
    /// <summary>A one-input identity function.</summary>
    private const string Identity = "<< /FunctionType 2 /Domain [0 1] /N 1 >>";

    /// <summary>The midpoint of the stitched domain.</summary>
    private const float Half = 0.5F;

    /// <summary>The tolerance for arithmetic on unit floats.</summary>
    private const float Tolerance = 1e-5F;

    /// <summary>Number of functions above the supported stitching limit.</summary>
    private const int LongStitch = 257;

    /// <summary>Stitched, exponential and array functions evaluate in the interval selected by the input.</summary>
    [Test]
    public void PiecesAgreeWithTheirFormulas() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, reverse, clamp) =>
    {
        var exponent = reverse ? 0 : 1;
        var other = $"<< /FunctionType 2 /Domain [0 1] /N {exponent} /C0 [1] /C1 [0] >>";
        var range = clamp ? "/Range [0 1]" : string.Empty;
        var stitch = $"<< /FunctionType 3 /Domain [0 1] /Functions [{Identity} {other}] /Bounds [0.5] /Encode [0 1 0 1] {range} >>";
        var function = PdfFunction.Parse(Value($"[{Identity} {stitch}]"))!;
        var x = (float)seed / byte.MaxValue;
        var result = new float[FunctionReader.PairSize];
        function.Evaluate([x], result);
        var expected = x < Half ? x / Half : 1 - MathF.Pow((x - Half) / Half, exponent);
        return function.InputCount == 1 && function.OutputCount == result.Length && Math.Abs(result[0] - x) < Tolerance
            && Math.Abs(result[1] - expected) < Tolerance && PdfFunction.Parse(Value($"[{Identity}]"))!.OutputCount == 1;
    });

    /// <summary>Incompatible shapes, domains, ranges and array sizes do not create partially valid functions.</summary>
    [Test]
    public void InvalidFunctionShapesAreRejected() => Gen.Byte.Sample(static sample =>
    {
        const string stitch = "/FunctionType 3 /Domain [0 1]";
        const string validChildren = $"/Functions [{Identity} {Identity}] /Encode [0 1 0 1]";
        var longPairs = string.Join(' ', Enumerable.Repeat("0 1", PdfFunction.MaxComponents + 1));
        var longOutput = string.Join(' ', Enumerable.Repeat("0", PdfFunction.MaxComponents + 1));
        var longFunctions = string.Join(' ', Enumerable.Repeat("0", LongStitch));
        string[] invalid =
        [
            "null", "[]", "[0]", $"<< /FunctionType {sample + LongStitch} /Domain [0 1] >>", "<< >>", $"<< /Domain [{longPairs}] >>",
            $"<< /Domain [0 1] /Range [{longPairs}] >>", "<< /Domain [] >>", "<< /Domain [0] >>", "<< /Domain [1 0] >>", "<< /Domain [false 1] >>",
            "<< /FunctionType 2 /Domain [0 1] >>", "<< /FunctionType 2 /Domain [0 1 0 1] /N 1 >>", $"<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [{longOutput}] >>",
            "<< /FunctionType 0 /Domain [0 1] >>", "<< /FunctionType 4 /Domain [0 1] >>", "<< /FunctionType 3 /Domain [0 1 0 1] >>",
            $"<< {stitch} >>", $"<< {stitch} /Functions [] >>", $"<< {stitch} /Functions [{longFunctions}] >>", $"<< {stitch} /Functions [null] >>",
            $"<< {stitch} {validChildren} >>", $"<< {stitch} {validChildren} /Bounds [] >>", $"<< {stitch} {validChildren} /Bounds [0 1] >>",
            $"<< {stitch} {validChildren} /Bounds [-1] >>", $"<< {stitch} {validChildren} /Bounds [2] >>", $"<< {stitch} {validChildren} /Bounds [0.5] /Range [0 1 0 1] >>",
            $"<< {stitch} /Functions [{Identity}] >>", $"<< {stitch} /Functions [{Identity}] /Encode [1] >>",
            $"<< {stitch} /Functions [{Identity} [{Identity} {Identity}]] >>", $"[[{Identity} {Identity}]]",
        ];
        var item = Value(Identity);
        var tooMany = FixTestHelpers.Array(Enumerable.Repeat(item, PdfFunction.MaxComponents + 1).ToArray());
        return Array.TrueForAll(invalid, static syntax => PdfFunction.Parse(Value(syntax)) is null)
            && PdfFunction.Parse(tooMany) is null && PdfFunction.Parse(item, int.MaxValue) is null;
    });

    /// <summary>A damaged function stream cannot supply a program.</summary>
    [Test]
    public void UnreadableDataIsNotAFunction() => Gen.Byte.Sample(static seed =>
    {
        var dictionary = Value("<< /FunctionType 4 /Domain [0 1] /Range [0 1] >>").AsDictionary()!;
        using var input = new DamagedInput(new byte[seed + 1]);
        using var source = new StreamPdfByteSource(input, 1, false);
        var stream = new PdfStream(dictionary, source, 0, seed + 1, default, false);
        return PdfFunction.Parse(PdfValue.FromStream(stream)) is null;
    });

    /// <summary>An explicit range sets the number of outputs even without C0 or C1.</summary>
    [Test]
    public void RangeDeterminesOutputCount() => Gen.Byte.Sample(static seed =>
    {
        var function = PdfFunction.Parse(Value("<< /FunctionType 2 /N 1 /Domain [0 1] /Range [0 1 0 1] >>"))!;
        var input = (float)seed / byte.MaxValue;
        var output = new float[FunctionReader.PairSize];
        function.Evaluate([input], output);
        return Array.TrueForAll(output, value => value - input is 0);
    });

    /// <summary>Out-of-domain inputs are clamped and short buffers cannot receive partial results.</summary>
    [Test]
    public void EdgeInputsAndPowers() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, shortInput) =>
    {
        var value = Value("<< /FunctionType 2 /Domain [0 1] /N -1 >>");
        var function = PdfFunction.Parse(value)!;
        var output = new float[1];
        function.Evaluate([float.NaN], output);
        if (output[0] is not 0)
        {
            return false;
        }

        function.Evaluate([seed + 1], output);
        if (output[0] is not 1 || PdfFunction.Interpolate(seed, 1, 1, 0, 1) is not 0)
        {
            return false;
        }

        try
        {
            function.Evaluate(shortInput ? [] : [seed], shortInput ? output : []);
            return false;
        }
        catch (ArgumentException)
        {
            return output[0] is 1;
        }
    });

    /// <summary>Reads a function value from dictionary syntax without a document or object resolver.</summary>
    /// <param name="syntax">The complete value.</param>
    /// <returns>The parsed value.</returns>
    internal static PdfValue Value(string syntax) => new PdfParser(Encoding.ASCII.GetBytes(syntax), 0, null, new()).ParseValue();

    /// <summary>A seekable backing stream that reports damaged data on its first read.</summary>
    /// <param name="bytes">The advertised file contents.</param>
    private sealed class DamagedInput(byte[] bytes) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => throw new InvalidDataException();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidDataException();
    }
}
