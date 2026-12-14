// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>
/// Decodes JPXDecode (JPEG 2000) images (ISO 32000-2 section 7.4.9) with the HyperCodecs JPEG 2000 reader, which also maps
/// the file's palette and channels and scales each channel to 8 bits. The image dictionary's /ColorSpace overrides the
/// file's colour boxes and then its /Decode applies; without /ColorSpace /Decode is ignored. An Indexed space reads the
/// raw palette indices. With <c>/SMaskInData 1</c> or <c>2</c> the opacity channel is the soft mask (for 2 the colours are
/// divided by it first), and an image mask reads the first channel as its 1-bit samples. Damaged data gives
/// <see langword="null"/>.
/// </summary>
internal static class JpxImageDecoder
{
    /// <summary>The bits of an output sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The <c>/SMaskInData</c> value that makes the alpha channel the soft mask.</summary>
    private const int SoftMaskInData = 1;

    /// <summary>The <c>/SMaskInData</c> value for colour channels that are premultiplied by the alpha channel.</summary>
    private const int PremultipliedSoftMask = 2;

    /// <summary>The first 8-bit sample that is a one bit in an image mask.</summary>
    private const int HalfScale = 128;

    /// <summary>The most significant bit of a byte.</summary>
    private const int HighBit = 0x80;

    /// <summary>The channels of a grey image, or grey with opacity, which both write one grey sample.</summary>
    private const int GrayChannels = 2;

    /// <summary>The colour channels of an RGB or YCbCr image.</summary>
    private const int ThreeChannels = 3;

    /// <summary>The colour channels of a CMYK image.</summary>
    private const int FourChannels = 4;

    /// <summary>The enumerated colour space code of CMYK (ISO/IEC 15444-2 table M.25).</summary>
    private const uint CmykCode = 12;

    /// <summary>The enumerated colour space code of CIELab.</summary>
    private const uint LabCode = 14;

    /// <summary>The enumerated colour space code of sRGB.</summary>
    private const uint SrgbCode = 16;

    /// <summary>The enumerated colour space code of greyscale.</summary>
    private const uint GrayCode = 17;

    /// <summary>The enumerated colour space code of sYCC.</summary>
    private const uint SyccCode = 18;

    /// <summary>The enumerated colour space code of e-sRGB.</summary>
    private const uint ExtendedSrgbCode = 20;

    /// <summary>The enumerated colour space code of ROMM-RGB.</summary>
    private const uint RommCode = 21;

    /// <summary>The enumerated colour space code of e-sYCC.</summary>
    private const uint ExtendedSyccCode = 24;

    /// <summary>How the channels become samples.</summary>
    internal enum PlanMode
    {
        /// <summary>The planned channels, each scaled to 8 bits.</summary>
        Channels = 0,

        /// <summary>The raw indices of one codestream component, for an Indexed colour space.</summary>
        Indices = 1,

        /// <summary>Three luma and chroma channels converted to RGB.</summary>
        LumaChroma = 2,

        /// <summary>Three CIELab channels converted to RGB.</summary>
        Lab = 3,
    }

    /// <summary>Decodes a JPX image, at a lower wavelet resolution when one is asked for and every tile has it.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="data">The JPX bytes: a JP2 or JPX file, or a raw codestream.</param>
    /// <param name="softMaskInData">The <c>/SMaskInData</c> entry, or zero.</param>
    /// <param name="reductionLevels">The finest wavelet levels to omit.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The image, or <see langword="null"/> when the data is damaged, unsupported or too large.</returns>
    internal static PdfImageData? Decode(in ImageHeader header, ReadOnlySpan<byte> data, int softMaskInData, int reductionLevels, ScratchPools scratchPools, CancellationToken cancellationToken)
    {
        try
        {
            return DecodeFile(header, data, softMaskInData, reductionLevels, scratchPools, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Checks both the packed pixel output and the decoder's planar sample buffer against the byte limit.</summary>
    /// <param name="pixels">The number of pixels across all rows.</param>
    /// <param name="samples">The total number of signed samples in all planes.</param>
    /// <returns>Whether both buffers fit.</returns>
    internal static bool FitsOutput(long pixels, int samples) =>
        (ulong)pixels <= ImageHeader.MaxDecodedBytes / PixelConverter.BytesPerPixel && (uint)samples <= ImageHeader.MaxDecodedBytes / sizeof(int);

    /// <summary>Chooses the output channels when the file supplies an enumeration or no usable colour specification.</summary>
    /// <param name="declared">The colour enumeration, or null for a raw codestream.</param>
    /// <param name="lab">Any explicit CIELab parameters.</param>
    /// <param name="colours">The channel indices in display order.</param>
    /// <param name="metadata">The mapping from logical channels to component planes.</param>
    /// <param name="planes">The sampling factors of the component planes.</param>
    /// <returns>The colour space and the channels it reads.</returns>
    internal static OutputPlan SelectDeclared(uint? declared, Jpeg2000CieLabParameters? lab, int[] colours, in Jpeg2000FileMetadata metadata, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        var count = colours.Length;
        return declared switch
        {
            GrayCode => Device(1, colours),
            SrgbCode or ExtendedSrgbCode or RommCode when count >= ThreeChannels => Device(ThreeChannels, colours),
            SyccCode or ExtendedSyccCode when count >= ThreeChannels => LumaChroma(declared == ExtendedSyccCode, colours),
            CmykCode when count >= FourChannels => Device(FourChannels, colours),
            LabCode when count >= ThreeChannels => new(PdfColorSpace.DeviceRgb, PlanMode.Lab, colours[..ThreeChannels], -1, false, false) { Lab = lab },
            null when count == ThreeChannels && HasReducedChroma(metadata, colours, planes) => LumaChroma(false, colours),
            _ => Device(count switch { <= GrayChannels => 1, ThreeChannels => ThreeChannels, _ => FourChannels }, colours),
        };
    }

    /// <summary>Chooses the output colour channels only when the codestream's layout fits the pixel and sample limits.</summary>
    /// <param name="header">The image dictionary.</param>
    /// <param name="metadata">The file's logical channels.</param>
    /// <param name="planes">The native components and their sampling factors.</param>
    /// <param name="layout">The dimensions and total samples supplied by the codestream.</param>
    /// <param name="softMaskInData">How the image uses opacity.</param>
    /// <param name="cancellationToken">Cancels reading the colour specifications.</param>
    /// <returns>The output plan, or null when the image cannot be converted.</returns>
    internal static OutputPlan? PlanLayout(
        in ImageHeader header,
        in Jpeg2000FileMetadata metadata,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000PlanarInformation layout,
        int softMaskInData,
        CancellationToken cancellationToken) =>
        metadata.Channels > 0 && !planes.IsEmpty && FitsOutput((long)layout.Size.Width * layout.Size.Height, layout.SampleCount)
            ? Plan(header, metadata, planes, softMaskInData, cancellationToken)
            : null;

    /// <summary>Orders channels in the absence of a channel definition box.</summary>
    /// <param name="count">The number of logical channels.</param>
    /// <param name="opacity">The JPX opacity box's association.</param>
    /// <returns>The colours in file order, with the last channel reserved for opacity when applicable.</returns>
    internal static ChannelOrder ImplicitChannels(int count, Jpeg2000AlphaAssociation opacity) =>
        opacity == Jpeg2000AlphaAssociation.None || count < GrayChannels
            ? new(AllChannels(count), -1)
            : new(AllChannels(count - 1), count - 1);

    /// <summary>Reads the file's channels, decodes its component planes and converts the channels.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="data">The JPX data.</param>
    /// <param name="softMaskInData">The <c>/SMaskInData</c> entry.</param>
    /// <param name="reductionLevels">The requested reduction.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The image, or <see langword="null"/>.</returns>
    private static PdfImageData? DecodeFile(in ImageHeader header, ReadOnlySpan<byte> data, int softMaskInData, int reductionLevels, ScratchPools scratchPools, CancellationToken cancellationToken)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(data, cancellationToken);
        if (reductionLevels > 0)
        {
            try
            {
                return DecodeAt(header, data, metadata, softMaskInData, reductionLevels, scratchPools, cancellationToken);
            }
            catch (ArgumentOutOfRangeException)
            {
                // A tile-component with fewer decompositions than asked for cannot be reduced, so the image decodes in full.
            }
        }

        return DecodeAt(header, data, metadata, softMaskInData, 0, scratchPools, cancellationToken);
    }

    /// <summary>Decodes the component planes at one resolution and converts the channels.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="data">The JPX data.</param>
    /// <param name="metadata">The file's channels and colour boxes.</param>
    /// <param name="softMaskInData">The <c>/SMaskInData</c> entry.</param>
    /// <param name="reduction">The finest wavelet levels to omit.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The image, or <see langword="null"/>.</returns>
    private static PdfImageData? DecodeAt(
        in ImageHeader header,
        ReadOnlySpan<byte> data,
        in Jpeg2000FileMetadata metadata,
        int softMaskInData,
        int reduction,
        ScratchPools scratchPools,
        CancellationToken cancellationToken)
    {
        var planes = new Jpeg2000ComponentPlane[metadata.Components];
        var layout = Jpeg2000Decoder.GetPlanarInformation(data, planes, reduction, cancellationToken);

        if (PlanLayout(header, metadata, planes, layout, softMaskInData, cancellationToken) is not { } plan)
        {
            return null;
        }

        var ints = scratchPools.Get<int>();
        var longs = scratchPools.Get<long>();
        var samples = ints.Rent(layout.SampleCount);
        var palette = longs.Rent(Math.Max(metadata.PaletteSampleCount, 1));
        try
        {
            var decoded = samples.AsSpan(0, layout.SampleCount);
            _ = Jpeg2000Decoder.DecodePlanar(data, decoded, reduction, cancellationToken);
            var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, decoded, palette, cancellationToken);
            return header.IsStencil
                ? ConvertStencil(header, rows, plan, scratchPools, cancellationToken)
                : Convert(header, rows, plan, scratchPools, cancellationToken);
        }
        finally
        {
            longs.Return(palette);
            ints.Return(samples);
        }
    }

    /// <summary>Decides which channels become samples and through which colour space.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="metadata">The file's channels and colour boxes.</param>
    /// <param name="planes">The component planes, which give each component's subsampling.</param>
    /// <param name="softMaskInData">The <c>/SMaskInData</c> entry.</param>
    /// <param name="cancellationToken">Cancels reading the colour specifications.</param>
    /// <returns>The plan, or <see langword="null"/> when the file has too few channels for the colour space.</returns>
    private static OutputPlan? Plan(in ImageHeader header, in Jpeg2000FileMetadata metadata, ReadOnlySpan<Jpeg2000ComponentPlane> planes, int softMaskInData, CancellationToken cancellationToken)
    {
        var (colours, declaredOpacity) = ReadChannels(metadata);

        // An image mask reads the first channel as 1-bit samples (ISO 32000-2 section 7.4.9); the dictionary has no colour space then.
        if (header.IsStencil)
        {
            return new(PdfColorSpace.DeviceGray, PlanMode.Channels, colours[..1], -1, false, false);
        }

        var plan = header.ColorSpace is { } dictionarySpace
            ? FromDictionary(dictionarySpace, metadata, colours)
            : FromProfile(metadata, colours, cancellationToken) ?? FromDeclared(metadata, colours, planes, cancellationToken);
        return plan is null ? null : plan with { Opacity = OpacityChannel(plan, colours, declaredOpacity, metadata.Channels, softMaskInData), Premultiplied = softMaskInData == PremultipliedSoftMask };
    }

    /// <summary>Reads which logical channels are colours, in colour order, and which one is the whole image's opacity.</summary>
    /// <param name="metadata">The file's channels.</param>
    /// <returns>The colour channels, and the opacity channel or -1 when no channel definition names one.</returns>
    private static ChannelOrder ReadChannels(in Jpeg2000FileMetadata metadata)
    {
        if (metadata.ChannelDefinitions == 0)
        {
            return ImplicitChannels(metadata.Channels, metadata.ImplicitOpacity);
        }

        var colours = new List<ColourChannel>(metadata.ChannelDefinitions);
        var opacity = ReadDefinitions(metadata, colours);
        if (colours.Count == 0)
        {
            // Definitions that name no colour channel leave the channels in file order.
            return new(AllChannels(metadata.Channels), opacity);
        }

        colours.Sort(static (left, right) => left.Association.CompareTo(right.Association));
        var ordered = new int[colours.Count];
        for (var i = 0; i < ordered.Length; i++)
        {
            ordered[i] = colours[i].Channel;
        }

        return new(ordered, opacity);
    }

    /// <summary>Collects the colour channels a channel definition box names and finds the whole image's opacity channel.</summary>
    /// <param name="metadata">The file's channels.</param>
    /// <param name="colours">Receives each colour channel with its colour association.</param>
    /// <returns>The opacity channel, or -1.</returns>
    private static int ReadDefinitions(in Jpeg2000FileMetadata metadata, List<ColourChannel> colours)
    {
        var opacity = -1;
        for (var i = 0; i < metadata.ChannelDefinitions; i++)
        {
            var definition = metadata.GetChannelDefinition(i);
            if (definition.Channel >= metadata.Channels)
            {
                continue;
            }

            if (definition.Kind == Jpeg2000ChannelKind.Color && definition.Association != 0)
            {
                colours.Add(new(definition.Association, definition.Channel));
            }
            else if (definition.Kind is Jpeg2000ChannelKind.Opacity or Jpeg2000ChannelKind.PremultipliedOpacity && definition.Association == 0)
            {
                opacity = definition.Channel;
            }
        }

        return opacity;
    }

    /// <summary>Lists every logical channel in file order.</summary>
    /// <param name="count">The number of channels.</param>
    /// <returns>The channel indices.</returns>
    private static int[] AllChannels(int count)
    {
        var all = new int[count];
        for (var i = 0; i < all.Length; i++)
        {
            all[i] = i;
        }

        return all;
    }

    /// <summary>Plans for the image dictionary's colour space.</summary>
    /// <param name="space">The colour space.</param>
    /// <param name="metadata">The file's channels.</param>
    /// <param name="colours">The colour channels.</param>
    /// <returns>The plan, or <see langword="null"/> when the file has too few channels.</returns>
    private static OutputPlan? FromDictionary(PdfColorSpace space, in Jpeg2000FileMetadata metadata, int[] colours)
    {
        if (space.Kind == PdfColorSpaceKind.Indexed)
        {
            // The raw indices are the first channel's codestream component, before the file's own palette.
            return new(space, PlanMode.Indices, [metadata.GetChannelMapping(colours[0]).Component], -1, false, true);
        }

        return space.Components > colours.Length ? null : new(space, PlanMode.Channels, colours[..space.Components], -1, false, true);
    }

    /// <summary>Plans for the ICC profile of the file's best usable colour specification.</summary>
    /// <param name="metadata">The file's colour boxes.</param>
    /// <param name="colours">The colour channels.</param>
    /// <param name="cancellationToken">Cancels reading the colour specifications.</param>
    /// <returns>The plan, or <see langword="null"/> when no profile can be used or the file has too few colour channels.</returns>
    private static OutputPlan? FromProfile(in Jpeg2000FileMetadata metadata, int[] colours, CancellationToken cancellationToken)
    {
        PdfColorSpace? best = null;
        var bestRank = int.MinValue;
        foreach (var specification in metadata.GetColorSpecifications(cancellationToken))
        {
            var rank = Rank(specification);
            if (specification.Method is not (Jpeg2000ColorMethod.RestrictedIcc or Jpeg2000ColorMethod.AnyIcc) || rank <= bestRank)
            {
                continue;
            }

            var space = JpxProfileSpace.Create(specification.IccProfile);
            if (space is null || space.Components > colours.Length)
            {
                continue;
            }

            best = space;
            bestRank = rank;
        }

        return best is { } chosen ? new(chosen, PlanMode.Channels, colours[..chosen.Components], -1, false, false) : null;
    }

    /// <summary>Plans for the file's best enumerated colour space, or by the number of colour channels when it declares none that fits.</summary>
    /// <param name="metadata">The file's colour boxes.</param>
    /// <param name="colours">The colour channels.</param>
    /// <param name="planes">The component planes.</param>
    /// <param name="cancellationToken">Cancels reading the colour specifications.</param>
    /// <returns>The plan.</returns>
    private static OutputPlan FromDeclared(in Jpeg2000FileMetadata metadata, int[] colours, ReadOnlySpan<Jpeg2000ComponentPlane> planes, CancellationToken cancellationToken)
    {
        uint? declared = null;
        Jpeg2000CieLabParameters? lab = null;
        var bestRank = int.MinValue;
        foreach (var specification in metadata.GetColorSpecifications(cancellationToken))
        {
            var rank = Rank(specification);
            if (specification.Method != Jpeg2000ColorMethod.Enumerated || rank <= bestRank)
            {
                continue;
            }

            declared = specification.EnumeratedColorSpace;
            lab = specification.CieLabParameters;
            bestRank = rank;
        }

        return SelectDeclared(declared, lab, colours, metadata, planes);
    }

    /// <summary>Ranks a colour specification: the higher precedence first, then the better approximation, 1 being best and 0 unknown.</summary>
    /// <param name="specification">The colour specification.</param>
    /// <returns>The rank; larger is better.</returns>
    private static int Rank(in Jpeg2000ColorSpecification specification) =>
        (specification.Precedence * (byte.MaxValue + 1)) - (specification.Approximation == 0 ? byte.MaxValue : specification.Approximation);

    /// <summary>Plans for a device colour space with a number of components.</summary>
    /// <param name="components">1, 3 or 4.</param>
    /// <param name="colours">The colour channels, at least that many.</param>
    /// <returns>The plan.</returns>
    private static OutputPlan Device(int components, int[] colours)
    {
        var space = components switch
        {
            1 => PdfColorSpace.DeviceGray,
            ThreeChannels => PdfColorSpace.DeviceRgb,
            _ => PdfColorSpace.DeviceCmyk,
        };
        return new(space, PlanMode.Channels, colours[..Math.Min(components, colours.Length)], -1, false, false);
    }

    /// <summary>Plans for luma and chroma channels converted to RGB.</summary>
    /// <param name="extended">Whether the channels are e-sYCC rather than sYCC.</param>
    /// <param name="colours">The colour channels, at least three.</param>
    /// <returns>The plan.</returns>
    private static OutputPlan LumaChroma(bool extended, int[] colours) =>
        new(PdfColorSpace.DeviceRgb, PlanMode.LumaChroma, colours[..ThreeChannels], -1, false, false) { Extended = extended };

    /// <summary>Determines whether the second and third colour channels are sampled more coarsely than the first, as YCbCr is.</summary>
    /// <param name="metadata">The file's channel mapping.</param>
    /// <param name="colours">The three colour channels.</param>
    /// <param name="planes">The component planes.</param>
    /// <returns><see langword="true"/> when the chroma channels are subsampled.</returns>
    private static bool HasReducedChroma(in Jpeg2000FileMetadata metadata, int[] colours, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        var luma = planes[metadata.GetChannelMapping(colours[0]).Component];
        var first = planes[metadata.GetChannelMapping(colours[1]).Component];
        var second = planes[metadata.GetChannelMapping(colours[2]).Component];
        return luma.HorizontalSampling == 1 && luma.VerticalSampling == 1
            && first.HorizontalSampling * first.VerticalSampling > 1
            && second.HorizontalSampling * second.VerticalSampling > 1;
    }

    /// <summary>Finds the channel that carries the soft mask in the data (<c>/SMaskInData</c> 1 or 2).</summary>
    /// <param name="plan">The output plan.</param>
    /// <param name="colours">The colour channels.</param>
    /// <param name="declared">The opacity channel a channel definition names, or -1.</param>
    /// <param name="channels">The logical channels in the file.</param>
    /// <param name="softMaskInData">The <c>/SMaskInData</c> entry.</param>
    /// <returns>The channel, or -1 when the data has no soft mask or the dictionary does not ask for it.</returns>
    private static int OpacityChannel(OutputPlan plan, int[] colours, int declared, int channels, int softMaskInData)
    {
        if (softMaskInData is not (SoftMaskInData or PremultipliedSoftMask) || plan.Mode == PlanMode.Indices)
        {
            return -1;
        }

        // A channel definition names the opacity channel; without one the channel after the colour channels is taken as it.
        if (declared >= 0)
        {
            return declared;
        }

        var next = plan.Channels.Length;
        return colours.Length == channels && next < channels ? next : -1;
    }

    /// <summary>Converts the rows through the colour space, applying any soft mask in the data.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="rows">The decoded channels.</param>
    /// <param name="plan">The output plan.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The image.</returns>
    private static PdfImageData Convert(in ImageHeader header, Jpeg2000SampleRows rows, OutputPlan plan, ScratchPools scratchPools, CancellationToken cancellationToken)
    {
        var samples = ForSamples(header, rows, plan);
        if (plan.Opacity < 0)
        {
            return PdfImageDecoder.DecodeRows(samples, new JpxImageRows(rows, plan, [], cancellationToken), scratchPools);
        }

        // A soft mask in the data multiplies into BGRA pixels, so those images are never gray. Only the alpha channel is
        // kept beside the pixels.
        var count = rows.Size.Width * rows.Size.Height;
        var pool = scratchPools.Get<byte>();
        var alpha = pool.Rent(count);
        try
        {
            var image = PdfImageDecoder.DecodeRows(samples with { Compact = false }, new JpxImageRows(rows, plan, alpha.AsSpan(0, count), cancellationToken), scratchPools);
            ImageAlpha.Multiply(image.Pixels, alpha.AsSpan(0, count));
            return image;
        }
        finally
        {
            pool.Return(alpha);
        }
    }

    /// <summary>Reads the first channel as the 1-bit samples of an image mask and decodes it to coverage.</summary>
    /// <param name="header">The image header, of an image mask.</param>
    /// <param name="rows">The decoded channels.</param>
    /// <param name="plan">The output plan, for the first channel as grey.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The coverage image.</returns>
    private static PdfImageData ConvertStencil(in ImageHeader header, Jpeg2000SampleRows rows, OutputPlan plan, ScratchPools scratchPools, CancellationToken cancellationToken)
    {
        var (width, height) = rows.Size;
        var mask = header with { Width = width, Height = height, BitsPerComponent = 1 };
        var length = mask.RowBytes * mask.Height;
        var bytes = scratchPools.Get<byte>();
        var packed = bytes.Rent(length);
        var samples = bytes.Rent(width);
        try
        {
            var target = packed.AsSpan(0, length);
            target.Clear();
            for (var y = 0; y < height; y++)
            {
                rows.CopyRow(y, plan.Channels, samples, cancellationToken);
                PackRow(samples.AsSpan(0, width), target.Slice(y * mask.RowBytes, mask.RowBytes));
            }

            return PdfImageDecoder.DecodeStencil(mask, target);
        }
        finally
        {
            bytes.Return(samples);
            bytes.Return(packed);
        }
    }

    /// <summary>Packs 8-bit samples to bits, most significant first: a sample of at least half scale is a one.</summary>
    /// <param name="samples">The samples of a row.</param>
    /// <param name="bits">The packed row, cleared.</param>
    private static void PackRow(ReadOnlySpan<byte> samples, Span<byte> bits)
    {
        for (var x = 0; x < samples.Length; x++)
        {
            if (samples[x] >= HalfScale)
            {
                bits[x / SampleBits] |= (byte)(HighBit >> (x % SampleBits));
            }
        }
    }

    /// <summary>Gets the header the 8-bit samples decode with.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="rows">The decoded channels.</param>
    /// <param name="plan">The output plan.</param>
    /// <returns>The header for sample decoding.</returns>
    private static ImageHeader ForSamples(in ImageHeader header, in Jpeg2000SampleRows rows, OutputPlan plan) => header with
    {
        Width = rows.Size.Width,
        Height = rows.Size.Height,
        BitsPerComponent = SampleBits,
        IsStencil = false,

        // The Decode array applies only when the dictionary gives the colour space (ISO 32000-2 section 7.4.9); the
        // raw indices of an Indexed space are not scaled samples, so they are never decoded.
        Decode = plan.KeepsDictionarySpace && plan.Mode != PlanMode.Indices ? header.Decode : null,
        ColorSpace = plan.ColorSpace,
        ColorKey = plan.KeepsDictionarySpace ? header.ColorKey : null,
    };

    /// <summary>The file channels that contribute colour and opacity.</summary>
    /// <param name="Colours">The colour channels in display order.</param>
    /// <param name="Opacity">The opacity channel, or -1 when absent.</param>
    internal readonly record struct ChannelOrder(int[] Colours, int Opacity);

    /// <summary>A channel definition for one colour component.</summary>
    /// <param name="Association">The order of this component in the colour space.</param>
    /// <param name="Channel">The channel index in the file.</param>
    private readonly record struct ColourChannel(int Association, int Channel);

    /// <summary>How the file's channels become the samples of a PDF colour space.</summary>
    /// <param name="ColorSpace">The colour space the samples go through.</param>
    /// <param name="Mode">How the channels become samples.</param>
    /// <param name="Channels">The logical channels in output order; for <see cref="PlanMode.Indices"/> the codestream component.</param>
    /// <param name="Opacity">The soft mask channel, or -1.</param>
    /// <param name="Premultiplied">Whether the colours are premultiplied by the soft mask.</param>
    /// <param name="KeepsDictionarySpace">Whether the colour space is the image dictionary's.</param>
    internal sealed record OutputPlan(PdfColorSpace ColorSpace, PlanMode Mode, int[] Channels, int Opacity, bool Premultiplied, bool KeepsDictionarySpace)
    {
        /// <summary>Gets a value indicating whether luma and chroma channels are e-sYCC.</summary>
        internal bool Extended { get; init; }

        /// <summary>Gets the CIELab range and offsets the file gives, or <see langword="null"/> for the defaults.</summary>
        internal Jpeg2000CieLabParameters? Lab { get; init; }
    }
}
