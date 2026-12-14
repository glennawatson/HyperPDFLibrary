// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperPdfLibrary.Graphics.Colors;

/// <summary>
/// Converts the colours of an ICC profile to sRGB with the HyperCodecs ICC transforms. The HyperCodecs transforms borrow
/// the profile bytes and cannot be stored, so each conversion reads them again from the bytes kept here. Instances are safe
/// to use from many threads.
/// </summary>
internal sealed class IccTransform
{
    /// <summary>The ICC signature of the Lab colour space.</summary>
    private const uint LabSpace = 0x4C616220;

    /// <summary>The ICC signature of the perceptual device-to-PCS table.</summary>
    private const uint PerceptualTable = 0x41324230;

    /// <summary>The ICC signature of the colorimetric device-to-PCS table.</summary>
    private const uint ColorimetricTable = 0x41324231;

    /// <summary>The ICC signature of the saturation device-to-PCS table.</summary>
    private const uint SaturationTable = 0x41324232;

    /// <summary>The table key of a matrix or grey profile, whose conversion does not depend on the intent.</summary>
    private const uint NoTable = 0;

    /// <summary>The bits of a sample in a row of image samples.</summary>
    private const int SampleBits = 8;

    /// <summary>The bits of a sample holding one colour.</summary>
    private const int WideSampleBits = 16;

    /// <summary>The bytes of a sample holding one colour.</summary>
    private const int WideSampleBytes = 2;

    /// <summary>The largest 16-bit sample.</summary>
    private const float WideMaximum = ushort.MaxValue;

    /// <summary>The span of Lab lightness.</summary>
    private const float LabLightnessRange = 100F;

    /// <summary>The offset that moves Lab a and b to zero and up.</summary>
    private const float LabChromaOffset = 128F;

    /// <summary>The span of Lab a and b in the ICC encoding.</summary>
    private const float LabChromaRange = 255F;

    /// <summary>The smallest Lab a or b.</summary>
    private const float LabChromaMinimum = -128F;

    /// <summary>The largest Lab a or b.</summary>
    private const float LabChromaMaximum = 127F;

    /// <summary>The components of an RGB profile.</summary>
    private const int RgbComponents = 3;

    /// <summary>The steps per channel of the colours that test whether a profile behaves as sRGB.</summary>
    private const int SrgbSteps = 6;

    /// <summary>The most an sRGB stand-in may move a test colour's channel, in 8-bit levels.</summary>
    private const int SrgbTolerance = 2;

    /// <summary>The offset of red in a BGRA pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The most colour components an ICC profile can have.</summary>
    private const int MaxComponents = 15;

    /// <summary>The first ICC major version with a fixed perceptual black.</summary>
    private const int FirstVersion4 = 4;

    /// <summary>The luminance of the ICC version 4 perceptual reference medium black.</summary>
    private const double PerceptualBlackLuminance = 0.0034731;

    /// <summary>How far black may move under a black point mapping that still counts as no change.</summary>
    private const double IdentityTolerance = 1e-9;

    /// <summary>The colours an absent or unreadable profile converts with: none.</summary>
    private const int NoComponents = -1;

    /// <summary>The matrix from D50 XYZ, the profile connection space, to linear sRGB, Bradford adapted.</summary>
    private static readonly Matrix3 XyzToSrgb = new(
        3.1338561F,
        -1.6168667F,
        -0.4906146F,
        -0.9787684F,
        1.9161415F,
        0.0334540F,
        0.0719453F,
        -0.2289914F,
        1.4052427F);

    /// <summary>The profile bytes.</summary>
    private readonly byte[] _profile;

    /// <summary>Whether the profile converts through a lookup table rather than a matrix or grey curve.</summary>
    private readonly bool _lookup;

    /// <summary>Whether the profile takes Lab colours.</summary>
    private readonly bool _labInput;

    /// <summary>The settings this transform converts with.</summary>
    private readonly Settings _settings;

    /// <summary>The transform made for the default rendering, which holds the variants.</summary>
    private readonly IccTransform _root;

    /// <summary>The transform for each rendering, on the root only.</summary>
    private readonly IccTransform?[] _renderings;

    /// <summary>Guards making variants on the root, and preparing the row lookup on each transform.</summary>
    private readonly Lock _gate = new();

    /// <summary>The last colour <see cref="ToRgb"/> converted, as fills often repeat one colour.</summary>
    private LastColor? _last;

    /// <summary>The prepared row lookup, or <see langword="null"/> before the first row tries to prepare it.</summary>
    private PreparedRows? _prepared;

    /// <summary>Initializes a new instance of the <see cref="IccTransform"/> class.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="lookup">Whether the profile converts through a lookup table.</param>
    /// <param name="components">The colour components.</param>
    /// <param name="labInput">Whether the profile takes Lab colours.</param>
    /// <param name="settings">The settings to convert with.</param>
    /// <param name="root">The root transform, or <see langword="null"/> when this is the root.</param>
    private IccTransform(byte[] profile, bool lookup, int components, bool labInput, in Settings settings, IccTransform? root)
    {
        _profile = profile;
        _lookup = lookup;
        Components = components;
        _labInput = labInput;
        _settings = settings;
        _root = root ?? this;
        _renderings = root is null ? new IccTransform?[IccRendering.Count] : [];
        IsSrgb = BehavesAsSrgb();
    }

    /// <summary>Gets a transform that stands for an absent or unreadable profile; it takes no colours.</summary>
    internal static IccTransform Unsupported { get; } = new([], false, NoComponents, false, default, null);

    /// <summary>Gets the number of colour components the profile takes.</summary>
    internal int Components { get; }

    /// <summary>Gets a value indicating whether the profile behaves as sRGB, so device RGB can stand in for it.</summary>
    internal bool IsSrgb { get; }

    /// <summary>Gets the component ranges as min/max pairs when the profile's colour space needs other than 0 to 1, or <see langword="null"/>.</summary>
    internal float[]? DefaultRange => _labInput
        ? [0F, LabLightnessRange, LabChromaMinimum, LabChromaMaximum, LabChromaMinimum, LabChromaMaximum]
        : null;

    /// <summary>Reads a profile, or gives <see langword="null"/> when HyperCodecs cannot convert with it.</summary>
    /// <param name="data">The profile bytes, kept by the transform.</param>
    /// <returns>The transform for the default rendering, or <see langword="null"/>.</returns>
    internal static IccTransform? Create(byte[] data)
    {
        try
        {
            var profile = IccProfile.Read(data, CancellationToken.None);
            var lookup = HasLookup(profile, out var components);
            if (!lookup)
            {
                components = IccMatrixTransform.Read(profile, CancellationToken.None).ChannelCount;
            }

            var settings = Resolve(profile, lookup, IccRendering.Default);
            var root = new IccTransform(data, lookup, components, profile.Header.ColorSpace == LabSpace, settings, null);
            root._renderings[IccRendering.Default.Slot] = root;

            // Some tags are only read when colours convert, so one conversion proves the profile is usable.
            Span<byte> samples = stackalloc byte[MaxComponents];
            Span<byte> pixel = stackalloc byte[PixelConverter.BytesPerPixel];
            samples.Clear();
            samples = samples[..components];
            root.ConvertRow(samples, pixel, 1);
            return root;
        }
        catch (Exception e) when (IsProfileError(e))
        {
            return null;
        }
    }

    /// <summary>Works out the black point mapping onto sRGB, whose black is XYZ zero.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="lookup">Whether the profile converts through a lookup table.</param>
    /// <param name="intent">The intent.</param>
    /// <returns>The mapping, or <see langword="null"/> when it changes nothing or the source black cannot be found.</returns>
    internal static IccProfileConnectionSpaceAdjustment? Compensation(IccProfile profile, bool lookup, IccLookupIntent intent)
    {
        try
        {
            // ISO 18619 fixes the perceptual and saturation black of a version 4 lookup profile at the perceptual reference
            // medium black, as Little CMS does. HyperCodecs 3.2.0 estimates it from the table instead.
            var fixedBlack = lookup && profile.Header.MajorVersion >= FirstVersion4 && intent is IccLookupIntent.Perceptual or IccLookupIntent.Saturation;
            var adjustment = fixedBlack
                ? IccProfileConnectionSpaceAdjustment.BlackPointCompensation(PerceptualBlackLuminance, 0)
                : IccProfileConnectionSpaceAdjustment.BlackPointCompensation(profile, intent, 0, CancellationToken.None);
            var black = adjustment.Apply(default);

            // The mapping always keeps white, so one that leaves black at zero changes nothing.
            return Math.Abs(black.X) + Math.Abs(black.Y) + Math.Abs(black.Z) < IdentityTolerance ? null : adjustment;
        }
        catch (Exception e) when (IsProfileError(e))
        {
            return null;
        }
    }

    /// <summary>Identifies failures that mean the input profile cannot supply a conversion.</summary>
    /// <param name="error">The error reported by the colour converter.</param>
    /// <returns>Whether to fall back rather than propagate the error.</returns>
    internal static bool IsProfileError(Exception error) => IsTableError(error) || error is ArgumentException;

    /// <summary>Identifies unreadable or unsupported transform tables.</summary>
    /// <param name="error">The error reported when reading the table.</param>
    /// <returns>Whether another transform may be tried.</returns>
    internal static bool IsTableError(Exception error) => error is InvalidDataException or NotSupportedException;

    /// <summary>Gets the transform for a rendering intent and black point choice.</summary>
    /// <param name="rendering">The rendering.</param>
    /// <returns>The transform; one shared with other renderings that convert the same way.</returns>
    internal IccTransform ForRendering(IccRendering rendering) =>
        Volatile.Read(ref _root._renderings[rendering.Slot]) ?? GetOrCreateRendering(rendering);

    /// <summary>Publishes the chosen rendering unless another reader already made it.</summary>
    /// <param name="rendering">The requested intent and compensation.</param>
    /// <returns>The transform shared by readers of this profile.</returns>
    internal IccTransform GetOrCreateRendering(IccRendering rendering)
    {
        var root = _root;
        var slot = rendering.Slot;
        lock (root._gate)
        {
            if (root._renderings[slot] is { } made)
            {
                return made;
            }

            var created = root.CreateVariant(rendering);
            Volatile.Write(ref root._renderings[slot], created);
            return created;
        }
    }

    /// <summary>Publishes the row lookup unless another reader has already prepared it.</summary>
    /// <returns>The shared lookup, or null when byte rows use the packed transform.</returns>
    internal IccPreparedLookup? GetOrPrepareLookup()
    {
        lock (_gate)
        {
            if (_prepared is { } made)
            {
                return made.Lookup;
            }

            // Documents share this grid for the lifetime of the transform.
            var created = new PreparedRows(_lookup ? Prepare() : null);
            Volatile.Write(ref _prepared, created);
            return created.Lookup;
        }
    }

    /// <summary>Converts a colour to sRGB.</summary>
    /// <param name="components">The components, in the profile's colour space.</param>
    /// <param name="rgb">Receives red, green and blue from 0 to 1.</param>
    internal void ToRgb(ReadOnlySpan<float> components, Span<float> rgb)
    {
        var input = components[..Components];
        var last = Volatile.Read(ref _last);
        if (last is not null && input.SequenceEqual(last.Input))
        {
            last.Rgb.CopyTo(rgb);
            return;
        }

        Span<float> normalized = stackalloc float[MaxComponents];
        normalized = normalized[..input.Length];
        for (var i = 0; i < input.Length; i++)
        {
            var value = Normalize(input[i], i);
            normalized[i] = float.IsNaN(value) ? 0F : Math.Clamp(value, 0F, 1F);
        }

        var converted = _lookup ? LookupToRgb(normalized) : MatrixToRgb(normalized);
        converted.CopyTo(rgb);
        Volatile.Write(ref _last, new(input.ToArray(), converted));
    }

    /// <summary>Converts a row of 8-bit samples, each the component scaled to 0..255, to opaque BGRA.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="bgra">Receives four bytes per pixel.</param>
    /// <param name="pixelCount">The number of pixels.</param>
    internal void ConvertRow(ReadOnlySpan<byte> samples, Span<byte> bgra, int pixelCount)
    {
        var source = samples[..(pixelCount * Components)];
        var destination = bgra[..(pixelCount * PixelConverter.BytesPerPixel)];
        if (PreparedLookup() is { } prepared)
        {
            prepared.TransformToBlueGreenRedAlpha(source, [], destination, CancellationToken.None);
            return;
        }

        Convert(new(source, pixelCount, SampleBits), destination);
    }

    /// <summary>Converts a row of 8-bit samples spread over component ranges to opaque BGRA.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="bgra">Receives four bytes per pixel.</param>
    /// <param name="pixelCount">The number of pixels.</param>
    /// <param name="decode">The profile input each sample's 0 and 255 stand for, from <see cref="NormalizeRange"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ConvertRow(ReadOnlySpan<byte> samples, Span<byte> bgra, int pixelCount, ReadOnlySpan<float> decode) =>
        Convert(new(samples[..(pixelCount * Components)], pixelCount, SampleBits, decode, default), bgra[..(pixelCount * PixelConverter.BytesPerPixel)]);

    /// <summary>Maps component ranges to the profile input from 0 to 1 that the ICC encoding gives them.</summary>
    /// <param name="range">The ranges as min/max pairs.</param>
    /// <returns>The mapped ranges, or <see langword="null"/> when one reaches outside the profile's input.</returns>
    internal float[]? NormalizeRange(float[] range)
    {
        var normalized = new float[range.Length];
        for (var i = 0; i < range.Length; i++)
        {
            var value = Normalize(range[i], i / PdfColorSpace.PairSize);
            if (value is < 0F or > 1F || float.IsNaN(value))
            {
                return null;
            }

            normalized[i] = value;
        }

        return normalized;
    }

    /// <summary>Determines whether a profile has a device-to-PCS lookup table HyperCodecs can read.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="components">Receives the lookup's components.</param>
    /// <returns><see langword="true"/> when the lookup is readable.</returns>
    private static bool HasLookup(IccProfile profile, out int components)
    {
        try
        {
            components = IccLookupTransform.Read(profile, IccLookupIntent.Perceptual, CancellationToken.None).ChannelCount;
            return true;
        }
        catch (Exception e) when (IsTableError(e))
        {
            // A damaged table falls back to the matrix or grey curve when the profile also has one.
            components = 0;
            return false;
        }
    }

    /// <summary>Works out how a rendering converts.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="lookup">Whether the profile converts through a lookup table.</param>
    /// <param name="rendering">The rendering.</param>
    /// <returns>The settings.</returns>
    private static Settings Resolve(IccProfile profile, bool lookup, IccRendering rendering)
    {
        // Absolute colorimetric reads the colorimetric table and does not simulate the media white point on a screen.
        var absolute = rendering.Intent == IccIntent.AbsoluteColorimetric;
        var intent = absolute ? IccLookupIntent.RelativeColorimetric : (IccLookupIntent)rendering.Intent;
        var table = lookup ? TableOf(profile, intent) : NoTable;
        return new(intent, table, rendering.Compensate && !absolute ? Compensation(profile, lookup, intent) : null);
    }

    /// <summary>Finds the table a lookup intent reads: its own, or the perceptual table when the profile lacks it.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="intent">The intent.</param>
    /// <returns>The table's signature.</returns>
    private static uint TableOf(IccProfile profile, IccLookupIntent intent)
    {
        var table = intent switch
        {
            IccLookupIntent.RelativeColorimetric => ColorimetricTable,
            IccLookupIntent.Saturation => SaturationTable,
            _ => PerceptualTable,
        };
        return profile.GetTag(table, CancellationToken.None).IsEmpty ? PerceptualTable : table;
    }

    /// <summary>Gets the 8-bit level of a test colour step.</summary>
    /// <param name="step">The step, from 0 to <see cref="SrgbSteps"/> - 1.</param>
    /// <returns>The level.</returns>
    private static byte Level(int step) => (byte)(step * PixelConverter.MaxByte / (SrgbSteps - 1));

    /// <summary>Makes, or finds, the transform for a rendering; called on the root under its lock.</summary>
    /// <param name="rendering">The rendering.</param>
    /// <returns>The transform.</returns>
    private IccTransform CreateVariant(IccRendering rendering)
    {
        var settings = Resolve(IccProfile.Read(_profile, CancellationToken.None), _lookup, rendering);
        foreach (var made in _renderings)
        {
            if (made is not null && made._settings.Table == settings.Table && made._settings.Compensation == settings.Compensation)
            {
                return made;
            }
        }

        return new(_profile, _lookup, Components, _labInput, settings, this);
    }

    /// <summary>Maps a component to the profile input from 0 to 1.</summary>
    /// <param name="value">The component.</param>
    /// <param name="index">Its index.</param>
    /// <returns>The profile input.</returns>
    private float Normalize(float value, int index)
    {
        if (!_labInput)
        {
            return value;
        }

        return index == 0 ? value / LabLightnessRange : (value + LabChromaOffset) / LabChromaRange;
    }

    /// <summary>Converts a colour through the lookup table to D50 XYZ, keeping full precision, then to sRGB.</summary>
    /// <param name="normalized">The profile input, each from 0 to 1.</param>
    /// <returns>Red, green and blue from 0 to 1.</returns>
    private float[] LookupToRgb(ReadOnlySpan<float> normalized)
    {
        var profile = IccProfile.Read(_profile, CancellationToken.None);
        var xyz = _settings.Compensation is { } compensation
            ? IccLookupTransform.Read(profile, _settings.Intent, in compensation, CancellationToken.None).ToXyz(normalized, CancellationToken.None)
            : IccLookupTransform.Read(profile, _settings.Intent, CancellationToken.None).ToXyz(normalized, CancellationToken.None);
        var linear = XyzToSrgb.Transform((float)xyz.X, (float)xyz.Y, (float)xyz.Z);
        return [SrgbTransfer.Encode(linear.X), SrgbTransfer.Encode(linear.Y), SrgbTransfer.Encode(linear.Z)];
    }

    /// <summary>Converts a colour through the matrix or grey curve, which HyperCodecs only converts as packed samples.</summary>
    /// <param name="normalized">The profile input, each from 0 to 1.</param>
    /// <returns>Red, green and blue from 0 to 1.</returns>
    private float[] MatrixToRgb(ReadOnlySpan<float> normalized)
    {
        Span<byte> samples = stackalloc byte[MaxComponents * WideSampleBytes];
        samples = samples[..(normalized.Length * WideSampleBytes)];
        for (var i = 0; i < normalized.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(samples[(i * WideSampleBytes)..], (ushort)MathF.Round(normalized[i] * WideMaximum));
        }

        Span<byte> pixel = stackalloc byte[PixelConverter.BytesPerPixel];
        Convert(new(samples, 1, WideSampleBits), pixel);
        return [pixel[RedOffset] / (float)PixelConverter.MaxByte, pixel[1] / (float)PixelConverter.MaxByte, pixel[0] / (float)PixelConverter.MaxByte];
    }

    /// <summary>Gets the lookup HyperCodecs prepared once for 8-bit rows, preparing it on first use.</summary>
    /// <returns>The prepared lookup, or <see langword="null"/> for a matrix or grey profile or a table HyperCodecs does not prepare.</returns>
    private IccPreparedLookup? PreparedLookup() => Volatile.Read(ref _prepared) is { } ready ? ready.Lookup : GetOrPrepareLookup();

    /// <summary>Evaluates the lookup once into the sRGB grid HyperCodecs interpolates for 8-bit rows.</summary>
    /// <returns>The prepared lookup, or <see langword="null"/> when HyperCodecs does not prepare this table.</returns>
    private IccPreparedLookup? Prepare()
    {
        var profile = IccProfile.Read(_profile, CancellationToken.None);
        return _settings.Compensation is { } compensation
            ? IccLookupTransform.Read(profile, _settings.Intent, in compensation, CancellationToken.None).Prepare(CancellationToken.None)
            : IccLookupTransform.Read(profile, _settings.Intent, CancellationToken.None).Prepare(CancellationToken.None);
    }

    /// <summary>Converts packed samples to BGRA through HyperCodecs.</summary>
    /// <param name="row">The samples.</param>
    /// <param name="bgra">Receives four bytes per pixel.</param>
    private void Convert(IccPackedRow row, Span<byte> bgra)
    {
        var profile = IccProfile.Read(_profile, CancellationToken.None);
        var intent = _settings.Intent;
        if (_settings.Compensation is { } compensation)
        {
            if (_lookup)
            {
                IccLookupTransform.Read(profile, intent, in compensation, CancellationToken.None).TransformToBlueGreenRedAlpha(row, bgra, CancellationToken.None);
            }
            else
            {
                IccMatrixTransform.Read(profile, intent, in compensation, CancellationToken.None).TransformToBlueGreenRedAlpha(row, bgra, CancellationToken.None);
            }

            return;
        }

        if (_lookup)
        {
            IccLookupTransform.Read(profile, intent, CancellationToken.None).TransformToBlueGreenRedAlpha(row, bgra, CancellationToken.None);
        }
        else
        {
            IccMatrixTransform.Read(profile, intent, CancellationToken.None).TransformToBlueGreenRedAlpha(row, bgra, CancellationToken.None);
        }
    }

    /// <summary>Checks whether an RGB profile leaves a grid of colours where sRGB would put them.</summary>
    /// <returns><see langword="true"/> when every test colour lands within <see cref="SrgbTolerance"/> levels.</returns>
    private bool BehavesAsSrgb()
    {
        if (Components != RgbComponents || _labInput)
        {
            return false;
        }

        const int Pixels = SrgbSteps * SrgbSteps * SrgbSteps;
        Span<byte> samples = stackalloc byte[Pixels * RgbComponents];
        Span<byte> bgra = stackalloc byte[Pixels * PixelConverter.BytesPerPixel];
        for (var p = 0; p < Pixels; p++)
        {
            samples[p * RgbComponents] = Level(p / (SrgbSteps * SrgbSteps));
            samples[(p * RgbComponents) + 1] = Level(p / SrgbSteps % SrgbSteps);
            samples[(p * RgbComponents) + RedOffset] = Level(p % SrgbSteps);
        }

        ConvertRow(samples, bgra, Pixels);
        for (var p = 0; p < Pixels; p++)
        {
            var pixel = bgra.Slice(p * PixelConverter.BytesPerPixel, PixelConverter.BytesPerPixel);
            var sample = samples.Slice(p * RgbComponents, RgbComponents);
            if (Math.Abs(pixel[RedOffset] - sample[0]) > SrgbTolerance
                || Math.Abs(pixel[1] - sample[1]) > SrgbTolerance
                || Math.Abs(pixel[0] - sample[RedOffset]) > SrgbTolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How a transform converts: the intent, the table it reads and the black point mapping.</summary>
    /// <param name="Intent">The intent passed to HyperCodecs.</param>
    /// <param name="Table">The lookup table the intent reads, or <see cref="NoTable"/> for a matrix or grey profile.</param>
    /// <param name="Compensation">The black point mapping, or <see langword="null"/>.</param>
    private readonly record struct Settings(IccLookupIntent Intent, uint Table, IccProfileConnectionSpaceAdjustment? Compensation);

    /// <summary>The outcome of preparing the row lookup.</summary>
    /// <param name="Lookup">The prepared lookup, or <see langword="null"/> when rows convert through the packed transform.</param>
    private sealed record PreparedRows(IccPreparedLookup? Lookup);

    /// <summary>A converted colour.</summary>
    /// <param name="Input">The components.</param>
    /// <param name="Rgb">The red, green and blue result.</param>
    private sealed record LastColor(float[] Input, float[] Rgb);
}
