// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks removal and counting of font descriptor glyph lists.</summary>
public sealed class Pdf20ConversionResourceFixesFuzzTests
{
    /// <summary>Each of the two deprecated entries contributes one change, without altering the original descriptor.</summary>
    [Test]
    public void FontDescriptorDropsOnlyPresentGlyphLists() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (characters, ids) =>
        {
            var original = new PdfDictionary(null);
            original.Set(KnownName.Type, PdfValue.FromName(KnownName.FontDescriptor));
            if (characters)
            {
                original.Set(KnownName.CharSet, PdfValue.FromString("/A/B"u8.ToArray()));
            }

            if (ids)
            {
                original.Set(KnownName.CIDSet, PdfValue.FromStream(new(new(null), [0xff])));
            }

            var tally = new Pdf20ConversionTally(new(new PdfNameTable()));
            PdfDictionary? copy = null;
            Pdf20ConversionResourceFixes.Fix(tally, original, ref copy);
            return tally.GlyphSets == original.Count - 1 && (copy ?? original).Count == 1 && (copy is not null) == (characters || ids);
        });
}
