// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks JPEG 2000 enumerated and embedded colour spaces, including n-component ICC signatures.</summary>
public sealed class PdfAJpxSpacesFuzzTests
{
    /// <summary>The offset of the space signature in the profile.</summary>
    private const int SpaceOffset = 16;

    /// <summary>JPEG 2000 enumerations have fixed component counts and do not carry an ICC payload.</summary>
    /// <param name="code">The enumerated colour space.</param>
    /// <param name="family">Its PDF family.</param>
    /// <param name="components">Its component count.</param>
    [Test]
    [Arguments(12, KnownName.DeviceCMYK, 4)]
    [Arguments(14, KnownName.Lab, 3)]
    [Arguments(16, KnownName.ICCBased, 3)]
    [Arguments(17, KnownName.ICCBased, 1)]
    [Arguments(18, KnownName.ICCBased, 3)]
    [Arguments(20, KnownName.ICCBased, 3)]
    [Arguments(21, KnownName.ICCBased, 3)]
    [Arguments(24, KnownName.ICCBased, 3)]
    public void EnumerationNamesOnlyStandardSpaces(int code, KnownName family, int components) =>
        Gen.OneOf(Gen.Long[long.MinValue, -1], Gen.Long[byte.MaxValue, long.MaxValue], Gen.Const(0x13L)).Sample(invalid =>
            PdfAJpxSpaces.FromEnumerated(code) == new PdfAJpxSpace(family, components, null) && PdfAJpxSpaces.FromEnumerated(invalid) is null);

    /// <summary>Both fixed and generic profile signatures require all four bytes. The returned profile is an independent copy.</summary>
    [Test]
    public void ProfileSignatureControlsComponentCount() =>
        Gen.Byte.Sample(static tail =>
        {
            foreach (var signature in new[] { "GRAY", "XYZ ", "Lab ", "Luv ", "YCbr", "Yxy ", "RGB ", "HSV ", "HLS ", "CMY ", "CMYK", "0CLR", "1CLR", "2CLR", "ACLR", "FCLR", "aCLR", "NOPE" })
            {
                var bytes = new byte[SpaceOffset + signature.Length + tail];
                _ = Encoding.ASCII.GetBytes(signature, bytes.AsSpan(SpaceOffset));
                var space = PdfAJpxSpaces.FromProfile(bytes);
                var shortHeader = PdfAJpxSpaces.FromProfile(bytes.AsSpan(0, SpaceOffset + signature.Length - 1));
                const int trichromatic = 3;
                const int fourComponents = 4;
                var count = signature switch
                {
                    "GRAY" => 1,
                    "CMYK" => fourComponents,
                    "0CLR" or "1CLR" or "aCLR" or "NOPE" => 0,
                    _ when signature.EndsWith("CLR", StringComparison.Ordinal) => int.Parse(signature.AsSpan(0, 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    _ => trichromatic,
                };
                var matches = count == 0 ? space is null : space is { Family: KnownName.ICCBased, Profile: { } saved } && space.Components == count
                    && !ReferenceEquals(bytes, saved) && saved.AsSpan().SequenceEqual(bytes);
                if (shortHeader is not null || !matches)
                {
                    return false;
                }
            }

            return true;
        });
}
