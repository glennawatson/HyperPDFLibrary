// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks source sample limits, inline abbreviations and the shape of decode and colour-key arrays.</summary>
public sealed class ImageHeaderFuzzTests
{
    /// <summary>Abbreviations take priority only inline; a key has two integers per component and never masks an inline image.</summary>
    [Test]
    public void AbbreviationsAndColourKeys() => Gen.Byte.Sample(static seed =>
    {
        var dict = FixTestHelpers.Dictionary(KnownName.Width, PdfValue.FromInteger(1));
        dict.Add(KnownName.W, PdfValue.FromInteger(seed + sizeof(ushort)));
        dict.Add(KnownName.Height, PdfValue.FromInteger(1));
        dict.Add(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceRGB));
        dict.Add(KnownName.CS, PdfValue.FromName(KnownName.DeviceGray));
        dict.Add(KnownName.Mask, FixTestHelpers.Numbers(seed, seed, 0, 1, 1, 1));
        var malformed = FixTestHelpers.Array(PdfValue.FromBoolean(false), PdfValue.FromInteger(1), PdfValue.FromInteger(0), PdfValue.FromInteger(1), PdfValue.FromInteger(0), PdfValue.FromInteger(1));
        dict.Add(KnownName.Decode, malformed);
        dict.Add(KnownName.D, FixTestHelpers.Numbers(1, 0));
        var normal = ImageHeader.FromXObject(dict, null);
        var inline = ImageHeader.FromInline(dict, null);
        if (normal is not { Width: 1, Components: 0x03, Decode: null, ColorKey: [var low, var high, 0, 1, 1, 1] }
            || low != seed || high != seed || inline is not { Components: 1, ColorKey: null, Decode: [1, 0] } single || single.Width != seed + sizeof(ushort))
        {
            return false;
        }

        dict.Set(KnownName.Mask, FixTestHelpers.Numbers(0));
        return ImageHeader.FromXObject(dict) is { ColorKey: null };
    });

    /// <summary>Declared dimensions obey both output and source byte budgets without allocating pixel storage.</summary>
    [Test]
    public void SizeLimitsAreCheckedBeforeDecoding() => Gen.Byte.Sample(static seed =>
    {
        var dict = FixTestHelpers.Dictionary(KnownName.Width, PdfValue.FromInteger(int.MaxValue - seed));
        dict.Add(KnownName.Height, PdfValue.FromInteger(int.MaxValue));
        dict.Add(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceCMYK));
        dict.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(ImageHeader.MaxBits));
        if (ImageHeader.FromXObject(dict) is not null)
        {
            return false;
        }

        dict.Set(KnownName.Height, PdfValue.FromInteger(1));
        var limit = ImageHeader.MaxDecodedBytes / (sizeof(uint) * sizeof(ushort));
        dict.Set(KnownName.Width, PdfValue.FromInteger((int)limit + 1 + seed));
        if (ImageHeader.FromXObject(dict) is not null)
        {
            return false;
        }

        dict.Set(KnownName.Width, PdfValue.FromInteger((int)limit - seed));
        return ImageHeader.FromXObject(dict) is { Components: sizeof(uint) } accepted && accepted.RowBytes == (limit - seed) * sizeof(uint) * sizeof(ushort);
    });
}
