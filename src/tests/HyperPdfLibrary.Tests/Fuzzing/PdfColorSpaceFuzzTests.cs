// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the common row, scalar and initial-colour contracts of PDF colour spaces.</summary>
public sealed class PdfColorSpaceFuzzTests
{
    /// <summary>Device-space scalar and row conversion agree for generated pixels and repeated pixels.</summary>
    [Test]
    public void DeviceRowsAndComponentCounts() => FuzzInputs.Bytes.Sample(static bytes =>
    {
        foreach (var space in new[] { PdfColorSpace.DeviceGray, PdfColorSpace.DeviceRgb, PdfColorSpace.DeviceCmyk })
        {
            var pixels = bytes.AsSpan(0, bytes.Length - (bytes.Length % space.Components));
            var initial = Enumerable.Repeat(-1F, space.Components).ToArray();
            space.GetInitialColor(initial);
            if (space.NamedKind != space.Kind || !ReferenceEquals(PdfColorSpace.FromComponents(space.Components), space) || !RowMatches(space, pixels)
                || Array.Exists(initial, static value => value < 0 || value > 1) || space.PaintsNothing || space.ColorantNames is not null)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Neither scalar nor row conversion writes partial colours when the input or output is too short.</summary>
    [Test]
    public void ShortBuffersAreRejected() => Gen.Byte.Sample(static seed =>
    {
        foreach (var space in new[] { PdfColorSpace.DeviceGray, PdfColorSpace.DeviceRgb, PdfColorSpace.DeviceCmyk })
        {
            var count = seed + 1;
            var samples = new byte[count * space.Components];
            var bgra = new byte[count * sizeof(uint)];
            var inputs = new float[space.Components];
            var rgb = new float[PdfColorSpace.RgbComponents];
            if (!Rejects(() => space.ToRgb(inputs.AsSpan(1), rgb)) || !Rejects(() => space.ToRgb(inputs, rgb.AsSpan(1)))
                || !Rejects(() => space.ConvertRow(samples.AsSpan(1), bgra, count)) || !Rejects(() => space.ConvertRow(samples, bgra.AsSpan(1), count))
                || !Rejects(() => space.ConvertRow(samples, bgra, -count)) || rgb.AsSpan().ContainsAnyExcept(0F) || bgra.AsSpan().ContainsAnyExcept((byte)0))
            {
                return false;
            }
        }

        return ReferenceEquals(PdfColorSpace.Parse(default, null), PdfColorSpace.DeviceGray);
    });

    /// <summary>Checks each BGRA channel against separately decoded scalar colours.</summary>
    /// <param name="space">The colour space.</param>
    /// <param name="samples">Complete source pixels.</param>
    /// <returns>Whether all pixel bytes are correct to within one rounding step.</returns>
    internal static bool RowMatches(PdfColorSpace space, ReadOnlySpan<byte> samples)
    {
        var pixels = samples.Length / space.Components;
        var row = new byte[pixels * sizeof(uint)];
        space.ConvertRow(samples, row, pixels);
        Span<float> channels = stackalloc float[PdfColorSpace.MaxComponents];
        channels = channels[..space.Components];
        Span<float> rgb = stackalloc float[PdfColorSpace.RgbComponents];
        var decode = space.GetDefaultDecode(PdfColorSpace.ByteBits);
        for (var p = 0; p < pixels; p++)
        {
            for (var c = 0; c < channels.Length; c++)
            {
                var low = decode[c + c];
                channels[c] = low + (samples[(p * channels.Length) + c] * (decode[c + c + 1] - low) / byte.MaxValue);
            }

            space.ToRgb(channels, rgb);
            var start = p * sizeof(uint);
            if (row[start + sizeof(uint) - 1] != byte.MaxValue)
            {
                return false;
            }

            for (var c = 0; c < rgb.Length; c++)
            {
                var rounded = (int)MathF.Round(Math.Clamp(rgb[c], 0, 1) * byte.MaxValue);
                if (Math.Abs(row[start + rgb.Length - 1 - c] - rounded) > 1)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks whether conversion rejected a short buffer or invalid count.</summary>
    /// <param name="convert">The conversion to check.</param>
    /// <returns>Whether an argument was rejected.</returns>
    private static bool Rejects(Action convert)
    {
        try
        {
            convert();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
