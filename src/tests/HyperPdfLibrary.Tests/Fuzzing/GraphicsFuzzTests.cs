// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Functions;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random functions and colour profiles: they parse or are refused, and what parses evaluates without throwing.</summary>
public sealed class GraphicsFuzzTests
{
    /// <summary>The most inputs and outputs of a generated function.</summary>
    private const int MaximumArity = 4;

    /// <summary>The most tokens in a generated PostScript program.</summary>
    private const int MaximumProgramTokens = 64;

    /// <summary>The most samples on one axis of a sampled function.</summary>
    private const int MaximumSamples = 6;

    /// <summary>The largest magnitude of a generated input.</summary>
    private const float InputRange = 1_000F;

    /// <summary>The most inputs a function is evaluated at.</summary>
    private const int MaximumEvaluations = 8;

    /// <summary>The weight of damaged real profiles against random bytes.</summary>
    private const int DamagedWeight = 3;

    /// <summary>The ICC version 4 header version.</summary>
    private const uint IccVersion4 = 0x04200000;

    /// <summary>The /FunctionType of a PostScript calculator function.</summary>
    private const int PostScriptType = 4;

    /// <summary>The numbers in one interval: a low and a high.</summary>
    private const int IntervalValues = 2;

    /// <summary>The colour components of an RGB profile.</summary>
    private const int RgbInputs = 3;

    /// <summary>The colour components of a CMYK profile.</summary>
    private const int CmykInputs = 4;

    /// <summary>The grid points per axis of a test profile's lookup table.</summary>
    private const int GridPoints = 2;

    /// <summary>The PostScript calculator words, including branches and stack operators that can underflow.</summary>
    private static readonly string[] PostScriptWords =
    [
        "abs", "add", "atan", "ceiling", "cos", "cvi", "cvr", "div", "exp", "floor", "idiv", "ln", "log", "mod", "mul", "neg",
        "round", "sin", "sqrt", "sub", "truncate", "and", "bitshift", "eq", "false", "ge", "gt", "le", "lt", "ne", "not", "or",
        "true", "xor", "if", "ifelse", "copy", "dup", "exch", "index", "pop", "roll", "{", "}", "0", "1", "-1", "2", "0.5", "3",
        "1e38", "-1e38", "100000", "frobnicate",
    ];

    /// <summary>The bits per sample a sampled function may name, including invalid ones.</summary>
    private static readonly int[] SampleBits = [0, 1, 2, 4, 8, 12, 16, 24, 32, 7];

    /// <summary>Gets a PostScript program body of random words.</summary>
    private static Gen<string> Program { get; } = Gen.OneOf(PostScriptWords).Array[0, MaximumProgramTokens].Select(static words => string.Join(' ', words));

    /// <summary>Gets the inputs to evaluate a function at, including values far outside its domain.</summary>
    private static Gen<float[][]> Inputs { get; } =
        Gen.OneOf(Gen.Float[-InputRange, InputRange], Gen.OneOf(float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0F, 1F))
            .Array[MaximumArity]
            .Array[1, MaximumEvaluations];

    /// <summary>Gets damaged copies of real ICC profiles.</summary>
    private static Gen<byte[]> DamagedProfiles { get; } = Gen.OneOf(
        FuzzInputs.Damaged(IccTestProfileBuilder.Lut8(RgbInputs, GridPoints, static input => input)),
        FuzzInputs.Damaged(IccTestProfileBuilder.Lut16(CmykInputs, GridPoints, static input => input[..RgbInputs])),
        FuzzInputs.Damaged(IccTestProfileBuilder.Profile(IccVersion4, "GRAY", "XYZ ")));

    /// <summary>Any PostScript calculator program is refused or evaluates at any inputs without throwing.</summary>
    [Test]
    public void PostScriptFunctionsEvaluateOrAreRefused() =>
        Gen.Select(Gen.Int[1, MaximumArity], Gen.Int[1, MaximumArity], Program, Inputs).Sample(static (inputs, outputs, program, points) =>
        {
            var dictionary = FunctionDictionary(PostScriptType, inputs, outputs);
            var function = PdfFunction.Parse(PdfValue.FromStream(new(dictionary, Encoding.ASCII.GetBytes($"{{ {program} }}"))));
            Evaluate(function, inputs, outputs, points);
        });

    /// <summary>Any sampled function, with any sizes, sample depth and data, is refused or evaluates at any inputs without throwing.</summary>
    [Test]
    public void SampledFunctionsEvaluateOrAreRefused() =>
        Gen.Select(Gen.Int[1, MaximumArity], Gen.Int[1, MaximumArity], Gen.Int[0, MaximumSamples].Array[MaximumArity], Gen.OneOf(SampleBits), Gen.Byte.Array[0, FuzzInputs.MaximumBytes], Inputs)
            .Sample(static (inputs, outputs, sizes, bits, data, points) =>
            {
                var dictionary = FunctionDictionary(0, inputs, outputs);
                dictionary.Add(KnownName.Size, PdfValue.FromArray(PdfArray.FromNumbers(null, [.. sizes.Take(inputs).Select(static size => (float)size)])));
                dictionary.Add(KnownName.BitsPerSample, PdfValue.FromInteger(bits));
                Evaluate(PdfFunction.Parse(PdfValue.FromStream(new(dictionary, data))), inputs, outputs, points);
            });

    /// <summary>Random bytes and damaged profiles build a colour transform or none, without throwing, and a transform converts any colour.</summary>
    [Test]
    public void IccProfilesLoadOrAreRefused() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, DamagedProfiles)).Sample(static profile =>
        {
            _ = IccTransform.Create(profile);
        });

    /// <summary>Builds a function dictionary with a domain and range of zero to one on every axis.</summary>
    /// <param name="type">The /FunctionType.</param>
    /// <param name="inputs">The number of inputs.</param>
    /// <param name="outputs">The number of outputs.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary FunctionDictionary(int type, int inputs, int outputs)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Add(KnownName.FunctionType, PdfValue.FromInteger(type));
        dictionary.Add(KnownName.Domain, PdfValue.FromArray(PdfArray.FromNumbers(null, UnitIntervals(inputs))));
        dictionary.Add(KnownName.Range, PdfValue.FromArray(PdfArray.FromNumbers(null, UnitIntervals(outputs))));
        return dictionary;
    }

    /// <summary>Makes zero-to-one intervals.</summary>
    /// <param name="count">The number of intervals.</param>
    /// <returns>The flattened pairs.</returns>
    private static float[] UnitIntervals(int count)
    {
        var values = new float[count * IntervalValues];
        for (var i = 1; i < values.Length; i += IntervalValues)
        {
            values[i] = 1;
        }

        return values;
    }

    /// <summary>Evaluates a function at each point, when it parsed.</summary>
    /// <param name="function">The function, or <see langword="null"/> when it was refused.</param>
    /// <param name="inputs">The number of inputs.</param>
    /// <param name="outputs">The number of outputs.</param>
    /// <param name="points">The points.</param>
    private static void Evaluate(PdfFunction? function, int inputs, int outputs, float[][] points)
    {
        if (function is null)
        {
            return;
        }

        var output = new float[outputs];
        foreach (var point in points)
        {
            function.Evaluate(point.AsSpan(0, inputs), output);
        }
    }
}
