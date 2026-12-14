// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks row padding, inline abbreviations and size limits for unfiltered inline images.</summary>
public sealed class InlineImageSizeFuzzTests
{
    /// <summary>The RGB component count.</summary>
    private const int Rgb = 3;

    /// <summary>The CMYK component count.</summary>
    private const int Cmyk = 4;

    /// <summary>The number of bits in each stored byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The largest image byte count supported by the length reader.</summary>
    private const long Limit = 1L << 31;

    /// <summary>The bit depths allowed by an inline image.</summary>
    private static readonly int[] Depths = [1, 2, 4, 8, 16];

    /// <summary>Each unfiltered row is padded independently; unknown dictionary entries do not affect its length.</summary>
    [Test]
    public void RowsArePaddedBeforeMultiplyingByHeight() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.OneOf(Depths)).Sample(static (x, y, bits) =>
        {
            var width = x + 1;
            var height = y + 1;
            var entries = $"/Unused << /Key [1 <<>>] >> /Width {width} /Height {height} /BitsPerComponent {bits} /ImageMask false";
            foreach (var space in new[] { "G", "DeviceGray", "CalGray", "I", "Indexed", "RGB", "DeviceRGB", "CalRGB", "CMYK", "DeviceCMYK" })
            {
                var components = space switch
                {
                    "CMYK" or "DeviceCMYK" => Cmyk,
                    "RGB" or "DeviceRGB" or "CalRGB" => Rgb,
                    _ => 1,
                };
                var expected = (((width * bits * components) + ByteBits - 1) / ByteBits) * height;
                if (!Matches($"{entries} /ColorSpace /{space}", expected) || !Matches($"{entries} /CS [/{space}]", expected))
                {
                    return false;
                }
            }

            return Matches($"/Decode [1 0] /CS [] /IM true /W {width} /H {height}", ((width + ByteBits - 1) / ByteBits) * height);
        });

    /// <summary>Short keys win in either order and a filter or malformed color space prevents a computed extent.</summary>
    [Test]
    public void AbbreviationsOverrideFullKeys() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (size, abbreviatedFirst) =>
        {
            var width = size + 1;
            var abbreviated = $"/W {width} /H 1 /CS /RGB /BPC 8 /IM false";
            const string full = "/Width 0 /Height 0 /ColorSpace /Unknown /BitsPerComponent 1 /ImageMask true";
            var entries = abbreviatedFirst ? $"{abbreviated} {full}" : $"{full} {abbreviated}";
            return Matches(entries, width * Rgb) && Rejected($"{entries} /F /Fl") && Rejected($"{entries} /Filter [/FlateDecode]")
                && Rejected($"/W {width} /H 1 /CS [/Custom] /BPC 8") && Rejected($"/W {width} /H 1 /CS /G /BPC 0")
                && Rejected("/W 1 /H 0") && Rejected("/H 1 /W +") && Rejected("/Unknown (string) /CS [");
        });

    /// <summary>Both the largest valid image and dimensions outside the arithmetic range have well-defined results.</summary>
    [Test]
    public void DimensionsCannotWrapToAnAcceptedLength() =>
        Gen.Byte.Sample(static extra =>
        {
            var oversize = Limit + extra + 1;
            return Matches($"/W 1 /H {Limit} /CS /G /BPC 8", Limit) && Matches($"/W {Limit} /H 1 /CS /G /BPC 8", Limit)
                && Rejected($"/W {oversize} /H 1 /BPC 8 /CS /G") && Rejected($"/W 1 /H {oversize} /BPC 8 /CS /G")
                && Rejected($"/W {long.MaxValue} /H {long.MaxValue} /BPC 16 /CS /CMYK");
        });

    /// <summary>Checks the computed byte size of an inline dictionary.</summary>
    /// <param name="entries">The dictionary body.</param>
    /// <param name="expected">The required byte count.</param>
    /// <returns>Whether the image has the expected known length.</returns>
    private static bool Matches(string entries, long expected) =>
        InlineImageSize.TryGetDataLength(Encoding.ASCII.GetBytes(entries), out var length) && length == expected;

    /// <summary>Checks that a dictionary does not provide a usable unfiltered extent.</summary>
    /// <param name="entries">The dictionary body.</param>
    /// <returns>Whether the extent was rejected.</returns>
    private static bool Rejected(string entries) => !InlineImageSize.TryGetDataLength(Encoding.ASCII.GetBytes(entries), out _);
}
