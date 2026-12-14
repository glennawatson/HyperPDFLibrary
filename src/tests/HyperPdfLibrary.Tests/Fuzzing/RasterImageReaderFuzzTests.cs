// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks raster filter names, colour resources, dimensions and image masks without decoding pixels.</summary>
public sealed class RasterImageReaderFuzzTests
{
    /// <summary>The points in an inch.</summary>
    private const int Inch = 72;

    /// <summary>Checks the reported spelling and status of each filter as a single name and in a chain.</summary>
    /// <param name="spelling">The full name or abbreviation.</param>
    /// <param name="expanded">The name in the report.</param>
    /// <param name="allowed">Whether a raster image may use it.</param>
    [Test]
    [Arguments("Fl", "FlateDecode", true)]
    [Arguments("FlateDecode", "FlateDecode", true)]
    [Arguments("CCF", "CCITTFaxDecode", true)]
    [Arguments("CCITTFaxDecode", "CCITTFaxDecode", true)]
    [Arguments("DCT", "DCTDecode", true)]
    [Arguments("DCTDecode", "DCTDecode", true)]
    [Arguments("JBIG2Decode", "JBIG2Decode", true)]
    [Arguments("JPXDecode", "JPXDecode", true)]
    [Arguments("AHx", "ASCIIHexDecode", false)]
    [Arguments("A85", "ASCII85Decode", false)]
    [Arguments("RL", "RunLengthDecode", false)]
    [Arguments("LZW", "LZWDecode", false)]
    [Arguments("Other", "Other", false)]
    public void FilterNamesAndResolution(string spelling, string expanded, bool allowed) =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample((width, height, inline) =>
        {
            var names = new PdfNameTable();
            var dictionary = new PdfDictionary(null);
            dictionary.Set(inline ? KnownName.W : KnownName.Width, PdfValue.FromInteger(width));
            dictionary.Set(inline ? KnownName.H : KnownName.Height, PdfValue.FromInteger(height));
            dictionary.Set(inline ? KnownName.IM : KnownName.ImageMask, PdfValue.FromBoolean(true));
            var filter = PdfValue.FromName(names.Intern(spelling));
            var key = inline ? KnownName.F : KnownName.Filter;
            dictionary.Set(key, filter);
            var image = RasterImageReader.Describe(names, dictionary, Matrix3x2.CreateScale(Inch), inline, null);
            var chain = new PdfArray(null);
            chain.Add(filter);
            chain.Add(PdfValue.FromName(KnownName.FlateDecode));
            dictionary.Set(key, PdfValue.FromArray(chain));
            var chained = RasterImageReader.Describe(names, dictionary, default, inline, null);
            return image.Width == width && image.Height == height && Math.Abs(image.HorizontalDpi - width) < float.Epsilon && Math.Abs(image.VerticalDpi - height) < float.Epsilon
                && image.IsInline == inline && image.BitsPerComponent == 1 && image.ColorSpace == "ImageMask"
                && image.UsesAllowedFilters == allowed && image.Filters.SequenceEqual([expanded])
                && chained.UsesAllowedFilters == allowed && chained.Filters.SequenceEqual([expanded, "FlateDecode"]) && Math.Abs(chained.HorizontalDpi) < float.Epsilon;
        });

    /// <summary>Checks full and abbreviated families supplied directly or via a page resource.</summary>
    /// <param name="name">The family in the stream.</param>
    /// <param name="expected">The expanded family.</param>
    [Test]
    [Arguments("G", "DeviceGray")]
    [Arguments("DeviceGray", "DeviceGray")]
    [Arguments("RGB", "DeviceRGB")]
    [Arguments("DeviceRGB", "DeviceRGB")]
    [Arguments("CMYK", "DeviceCMYK")]
    [Arguments("DeviceCMYK", "DeviceCMYK")]
    [Arguments("I", "Indexed")]
    [Arguments("Indexed", "Indexed")]
    [Arguments("ICCBased", "ICCBased")]
    [Arguments("DeviceN", "DeviceN")]
    public void ColourFamiliesResolveThroughResources(string name, string expected) => Gen.Select(Gen.Byte, Gen.Bool).Sample((bits, inline) =>
    {
        var names = new PdfNameTable();
        var family = PdfValue.FromName(names.Intern(Encoding.UTF8.GetBytes(name)));
        var alias = names.Intern("Alias"u8);
        var spaces = new PdfDictionary(null);
        var dictionary = new PdfDictionary(null);
        dictionary.Set(inline ? KnownName.BPC : KnownName.BitsPerComponent, PdfValue.FromInteger(bits));
        var colorKey = inline ? KnownName.CS : KnownName.ColorSpace;
        var array = new PdfArray(null);
        dictionary.Set(KnownName.Filter, PdfValue.FromArray(array));
        var missing = RasterImageReader.Describe(names, dictionary, default, inline, spaces);
        dictionary.Set(colorKey, family);
        var direct = RasterImageReader.Describe(names, dictionary, default, inline, null);
        array.Add(family);
        dictionary.Set(colorKey, PdfValue.FromArray(array));
        var arrayFamily = RasterImageReader.Describe(names, dictionary, default, inline, null);
        dictionary.Set(colorKey, PdfValue.FromName(alias));
        spaces.Set(alias, PdfValue.FromArray(array));
        var resolved = RasterImageReader.Describe(names, dictionary, default, inline, spaces);
        spaces.Set(alias, family);
        var named = RasterImageReader.Describe(names, dictionary, default, inline, spaces);
        spaces.Set(alias, PdfValue.FromInteger(1));
        var fallback = RasterImageReader.Describe(names, dictionary, default, inline, spaces);
        return missing.Filters.Length == 0 && missing.ColorSpace.Length == 0 && direct.BitsPerComponent == bits && direct.ColorSpace == expected
            && arrayFamily.ColorSpace == expected && resolved.ColorSpace == expected && named.ColorSpace == expected && fallback.ColorSpace == "Alias";
    });
}
