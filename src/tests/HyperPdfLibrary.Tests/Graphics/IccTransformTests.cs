// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Icc;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Filters;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>Tests the seam between ICCBased colour spaces and the HyperCodecs ICC transforms they convert with.</summary>
public class IccTransformTests
{
    /// <summary>The components of an RGB profile.</summary>
    private const int RgbComponents = 3;

    /// <summary>The components of a CMYK profile.</summary>
    private const int CmykComponents = 4;

    /// <summary>The seed of the random CMYK rows.</summary>
    private const uint Seed = 424_242;

    /// <summary>The bytes of a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The pixels in a test row.</summary>
    private const int Pixels = 64;

    /// <summary>The step between neighbouring test samples.</summary>
    private const int SampleStep = 4;

    /// <summary>The offset of red in a BGRA pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The largest 8-bit level.</summary>
    private const float ByteScale = 255F;

    /// <summary>The most a row may differ from single colours, in levels, as rows quantize their input to 8 bits.</summary>
    private const float RowTolerance = 1F;

    /// <summary>The top of the test range.</summary>
    private const float HalfRange = 0.5F;

    /// <summary>The entries of a sampled curve.</summary>
    private const int CurveEntries = 4096;

    /// <summary>The largest 16-bit curve value.</summary>
    private const double CurveScale = ushort.MaxValue;

    /// <summary>The u8Fixed8 gamma of 1.0.</summary>
    private const ushort LinearGamma = 0x0100;

    /// <summary>The u8Fixed8 gamma of about 2.2.</summary>
    private const ushort Gamma22 = 0x0233;

    /// <summary>The offset of the version in an ICC header.</summary>
    private const int VersionOffset = 8;

    /// <summary>The mid grey sample.</summary>
    private const byte MidSample = 128;

    /// <summary>The sRGB transfer's linear limit, in encoded values.</summary>
    private const double SrgbLinearLimit = 0.04045;

    /// <summary>The sRGB transfer's linear slope.</summary>
    private const double SrgbSlope = 12.92;

    /// <summary>The sRGB transfer's offset.</summary>
    private const double SrgbOffset = 0.055;

    /// <summary>The sRGB transfer's scale.</summary>
    private const double SrgbScale = 1.055;

    /// <summary>The sRGB transfer's exponent.</summary>
    private const double SrgbExponent = 2.4;

    /// <summary>The D50 white point.</summary>
    private static readonly IccXyz D50 = new(0.9642, 1.0, 0.8249);

    /// <summary>The D50-adapted sRGB red colorant.</summary>
    private static readonly IccXyz RedColorant = new(0.4361, 0.2225, 0.0139);

    /// <summary>The D50-adapted sRGB green colorant.</summary>
    private static readonly IccXyz GreenColorant = new(0.3851, 0.7169, 0.0971);

    /// <summary>The D50-adapted sRGB blue colorant.</summary>
    private static readonly IccXyz BlueColorant = new(0.1431, 0.0606, 0.7141);

    /// <summary>A row of RGB pixels with every channel's value different.</summary>
    private static readonly byte[] GradientRow = BuildGradient();

    /// <summary>Verifies that an ICCBased row converts to exactly the BGRA HyperCodecs gives for that profile.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RowsMatchTheHyperCodecsTransform(CancellationToken cancellationToken)
    {
        var profile = Display([Gamma22]);
        var space = IccSpace(profile, RgbComponents, KnownName.DeviceRGB, null);
        var converted = new byte[Pixels * BytesPerPixel];
        space.ConvertRow(GradientRow, converted, Pixels);

        await Assert.That(converted).IsEquivalentTo(HyperCodecsRow(profile, GradientRow, cancellationToken));
    }

    /// <summary>Verifies that lookup table rows, which convert through the prepared grid, stay within one level of the exact HyperCodecs transform.</summary>
    /// <param name="mab">Whether to use the version 4 'mAB ' fixture rather than the 'mft2' one.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LookupRowsStayWithinOneLevelOfTheExactTransform(bool mab, CancellationToken cancellationToken)
    {
        var profile = mab ? IccCmykFixture.BuildMab() : IccCmykFixture.BuildMft2();
        var samples = new SampleRandom(Seed).NextBytes(Pixels * CmykComponents);
        var space = IccSpace(profile, CmykComponents, KnownName.DeviceCMYK, null);
        var converted = new byte[Pixels * BytesPerPixel];
        space.ConvertRow(samples, converted, Pixels);

        var parsed = IccProfile.Read(profile, cancellationToken);
        var compensation = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(parsed, IccLookupIntent.RelativeColorimetric, 0, cancellationToken);
        var exact = new byte[Pixels * BytesPerPixel];
        IccLookupTransform.Read(parsed, IccLookupIntent.RelativeColorimetric, in compensation, cancellationToken)
            .TransformToBlueGreenRedAlpha(new(samples, Pixels, PdfColorSpace.ByteBits), exact, cancellationToken);
        var worst = 0;
        for (var i = 0; i < exact.Length; i++)
        {
            worst = Math.Max(worst, Math.Abs(converted[i] - exact[i]));
        }

        await Assert.That(worst).IsLessThanOrEqualTo(1);
    }

    /// <summary>Verifies that a /Range other than 0 to 1 converts whole rows the same as each decoded colour on its own.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RangeRowsAgreeWithSingleColours()
    {
        var space = IccSpace(Display([Gamma22]), RgbComponents, KnownName.DeviceRGB, [0, HalfRange, 0, HalfRange, 0, HalfRange]);
        var converted = new byte[Pixels * BytesPerPixel];
        space.ConvertRow(GradientRow, converted, Pixels);
        var rgb = new float[RgbComponents];
        var worst = 0F;
        for (var p = 0; p < Pixels; p++)
        {
            var sample = GradientRow.AsSpan(p * RgbComponents, RgbComponents);
            space.ToRgb([sample[0] / ByteScale * HalfRange, sample[1] / ByteScale * HalfRange, sample[RedOffset] / ByteScale * HalfRange], rgb);
            var pixel = converted.AsSpan(p * BytesPerPixel, BytesPerPixel);
            worst = Math.Max(worst, Math.Abs(pixel[RedOffset] - (rgb[0] * ByteScale)));
            worst = Math.Max(worst, Math.Abs(pixel[1] - (rgb[1] * ByteScale)));
            worst = Math.Max(worst, Math.Abs(pixel[0] - (rgb[RedOffset] * ByteScale)));
        }

        await Assert.That(worst).IsLessThanOrEqualTo(RowTolerance);
    }

    /// <summary>Verifies that a profile with the sRGB colorants and curve stands in for device RGB, and a linear one does not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnlyAnSrgbProfileStandsInForDeviceRgb()
    {
        var srgb = IccTransform.Create(Display(SrgbCurve()));
        var linear = IccTransform.Create(Display([LinearGamma]));

        await Assert.That(srgb).IsNotNull();
        await Assert.That(linear).IsNotNull();
        await Assert.That(srgb!.IsSrgb).IsTrue();
        await Assert.That(linear!.IsSrgb).IsFalse();
    }

    /// <summary>Verifies that a profile HyperCodecs refuses, here one whose header gives no ICC version, converts through the alternate.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RefusedProfileConvertsThroughTheAlternate()
    {
        var profile = Display([LinearGamma]);
        profile[VersionOffset] = 0;
        var space = IccSpace(profile, RgbComponents, KnownName.DeviceRGB, null);
        var converted = new byte[BytesPerPixel];
        space.ConvertRow([MidSample, MidSample, MidSample], converted, 1);

        await Assert.That(IccTransform.Create(profile)).IsNull();
        await Assert.That(converted).IsEquivalentTo(FixTestHelpers.Bgra(MidSample, MidSample, MidSample));
    }

    /// <summary>Encodes a display profile with the sRGB colorants and one curve for every channel.</summary>
    /// <param name="curve">The curve: one u8Fixed8 gamma, or sampled 16-bit values.</param>
    /// <returns>The profile bytes.</returns>
    internal static byte[] Display(ushort[] curve)
    {
        var profile = new IccRedGreenBlueDisplayProfile(
            "Test",
            "None",
            DateTimeOffset.UnixEpoch,
            D50,
            new(RedColorant, curve),
            new(GreenColorant, curve),
            new(BlueColorant, curve));
        var output = new ArrayBufferWriter<byte>();
        IccProfileEncoder.Encode(profile, output, CancellationToken.None);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Samples the sRGB decoding curve.</summary>
    /// <returns>The curve values.</returns>
    internal static ushort[] SrgbCurve()
    {
        var curve = new ushort[CurveEntries];
        for (var i = 0; i < curve.Length; i++)
        {
            var encoded = i / (double)(CurveEntries - 1);
            var linear = encoded <= SrgbLinearLimit ? encoded / SrgbSlope : Math.Pow((encoded + SrgbOffset) / SrgbScale, SrgbExponent);
            curve[i] = (ushort)Math.Round(linear * CurveScale);
        }

        return curve;
    }

    /// <summary>Converts a row straight through the HyperCodecs matrix transform.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="samples">The 8-bit RGB samples.</param>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    /// <returns>The BGRA pixels.</returns>
    private static byte[] HyperCodecsRow(byte[] profile, byte[] samples, CancellationToken cancellationToken)
    {
        var bgra = new byte[samples.Length / RgbComponents * BytesPerPixel];
        IccMatrixTransform.Read(IccProfile.Read(profile, cancellationToken), IccLookupIntent.RelativeColorimetric, cancellationToken)
            .TransformToBlueGreenRedAlpha(new(samples, samples.Length / RgbComponents, PdfColorSpace.ByteBits), bgra, cancellationToken);
        return bgra;
    }

    /// <summary>Creates an ICCBased colour space with a device alternate.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="components">The /N value.</param>
    /// <param name="alternate">The device alternate.</param>
    /// <param name="range">The /Range, or <see langword="null"/> for the default.</param>
    /// <returns>The space.</returns>
    private static PdfColorSpace IccSpace(byte[] profile, int components, KnownName alternate, float[]? range)
    {
        var dictionary = FixTestHelpers.Dictionary(KnownName.N, PdfValue.FromInteger(components));
        dictionary.Add(KnownName.Alternate, FixTestHelpers.Name(alternate));
        if (range is not null)
        {
            dictionary.Add(KnownName.Range, FixTestHelpers.Numbers(range));
        }

        var stream = new PdfStream(dictionary, profile);
        return PdfColorSpace.Parse(FixTestHelpers.Array(FixTestHelpers.Name(KnownName.ICCBased), PdfValue.FromStream(stream)), null);
    }

    /// <summary>Builds a row whose channels run through different levels.</summary>
    /// <returns>The samples.</returns>
    private static byte[] BuildGradient()
    {
        var row = new byte[Pixels * RgbComponents];
        for (var p = 0; p < Pixels; p++)
        {
            row[p * RgbComponents] = (byte)(p * SampleStep);
            row[(p * RgbComponents) + 1] = (byte)(byte.MaxValue - (p * SampleStep));
            row[(p * RgbComponents) + RedOffset] = (byte)(p * SampleStep / RedOffset);
        }

        return row;
    }
}
