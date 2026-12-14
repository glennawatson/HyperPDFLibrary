// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that recolouring changes only colour setters and leaves all other content intact.</summary>
public sealed class PdfAppearanceColorsFuzzTests
{
    /// <summary>The RGB encoding of red.</summary>
    private const uint Red = 0xFF0000;

    /// <summary>The RGB encoding of white.</summary>
    private const uint White = 0xFFFFFF;

    /// <summary>The number of generated replacement colours.</summary>
    private const int Samples = 32;

    /// <summary>Every device colour operator yields its colour, and all colour and space operators accept the replacement.</summary>
    [Test]
    public void DeviceColorsAndColorSpacesCanBeRewritten() =>
        Gen.Select(Gen.UInt[0, White], Gen.Bool).Sample(
            static (replacement, box) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var dictionary = new PdfDictionary(store);
                dictionary.Set(KnownName.Rotate, PdfValue.FromInteger(1));
                dictionary.Set(KnownName.Length, PdfValue.FromInteger(0));
                dictionary.Set(KnownName.Filter, PdfValue.FromArray(new(store)));
                dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(new(store)));
                if (box)
                {
                    dictionary.Set(KnownName.BBox, PdfValue.FromArray(new PdfRectangle(0, 0, 1, 1).ToArray(store)));
                }

                return Check("1 g", White) && Check("1 G", White) && Check("1 0 0 rg", Red) && Check("1 0 0 RG", Red)
                    && Check("0 1 1 0 k", Red) && Check("0 1 1 0 K", Red) && Check("/Pattern cs", null)
                    && Check("/Pattern CS", null) && Check("0 sc", null) && Check("0 SC", null)
                    && Check("/spot scn", null) && Check("/spot SCN", null) && Check("rg", 0);

                bool Check(string setter, uint? first)
                {
                    const string prefix = "q true false null ignored 1 rG ";
                    var source = new PdfStream(dictionary, Encoding.ASCII.GetBytes($"{prefix}{setter} Q"));
                    var found = PdfAppearanceColors.TryReadFirstColor(source, store.Names, out var rgb);
                    var changed = PdfAppearanceColors.Recolor(source, replacement);
                    return found == first.HasValue && rgb == first.GetValueOrDefault() && changed is not null
                        && changed.Dictionary.GetInt32(KnownName.Rotate) == 1 && !changed.Dictionary.ContainsKey(KnownName.DecodeParms)
                        && Encoding.ASCII.GetString(changed.DecodeToArray()).StartsWith(prefix, StringComparison.Ordinal)
                        && PdfAppearanceColors.TryReadFirstColor(changed, store.Names, out var after) && after == replacement;
                }
            },
            iter: Samples);

    /// <summary>Unknown mixed-case operators and inline images are never rewritten as device colours.</summary>
    [Test]
    public void UnknownOperatorsAndInlineImagesAreNotRewritten() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick("rG", "Rg", "sCn", "scN", "q Q", "1 g BI"))).Sample(static content =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var stream = new PdfStream(new(document.Objects), Encoding.ASCII.GetBytes(content));
            return PdfAppearanceColors.Recolor(stream, Red) is null;
        });
}
