// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font slot selection, cache ownership and handling of damaged packed programs.</summary>
public sealed class BundledFacesFuzzTests
{
    /// <summary>Every style selects its named face, with fresh faces and service-cached faces sharing only immutable program data.</summary>
    [Test]
    public void FamiliesAndStylesSelectPrograms() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(
        static (seed, bold, italic) =>
        {
            var resources = new PdfFontResources();
            foreach (var family in Enum.GetValues<BundledFamily>())
            {
                var name = BundledFaces.ResourceName(family, bold, italic);
                using var cached = BundledFaces.Get(resources, family, bold, italic);
                using var fresh = BundledFaces.Read(resources, family, bold, italic);
                var stored = BundledFaces.Program(resources, family, bold, italic);
                var copy = BundledFaces.Decode(family, bold, italic);
                if (cached is null || fresh is null || cached.FamilyName != name || fresh.FamilyName != name || fresh.GlyphCount != cached.GlyphCount
                    || !ReferenceEquals(cached, BundledFaces.Get(resources, family, bold, italic)) || ReferenceEquals(cached.Maps, fresh.Maps)
                    || stored is null || copy is null || ReferenceEquals(stored, copy) || !stored.AsSpan().SequenceEqual(copy) || cached.GetGlyph(seed) != fresh.GetGlyph(seed))
                {
                    return false;
                }

                resources.Faces.Faces[BundledFaces.SlotOf(family, bold, italic)] = null;
                using var rebuilt = BundledFaces.Get(resources, family, bold, italic);
                if (!ReferenceEquals(rebuilt?.Maps, cached.Maps))
                {
                    return false;
                }
            }

            return true;
        },
        iter: sizeof(ushort));

    /// <summary>An absent or damaged packed resource is not published as a face.</summary>
    [Test]
    public void MissingAndDamagedPrograms() => Gen.Byte.Sample(static seed =>
    {
        using var broken = new MemoryStream([seed]);
        var resources = new PdfFontResources();
        byte[]? slot = null;
        byte[] first = [seed];
        resources.Faces.Decoded[BundledFaces.SlotOf(BundledFamily.Sans, false, false)] = [seed];
        return BundledFaces.PublishDecoded(ref slot, null) is null && ReferenceEquals(first, BundledFaces.PublishDecoded(ref slot, first))
            && ReferenceEquals(first, BundledFaces.PublishDecoded(ref slot, [(byte)~seed])) && BundledFaces.DecodeResource(null) is null && BundledFaces.DecodeResource(broken) is null
            && BundledFaces.Read(resources, BundledFamily.Sans, false, false) is null && BundledFaces.Get(resources, BundledFamily.Sans, false, false) is null;
    });
}
