// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks style choices when a typeface has only some of its faces.</summary>
public sealed class PdfFontFamilyFuzzTests
{
    /// <summary>A bold italic request falls back to bold before italic; a plain request never selects either of them.</summary>
    [Test]
    public void SelectUsesOnlyAvailableFaces()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var regular = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        var bold = creator.AddBuiltInFont(AppearanceFont.HelveticaBold);
        var italic = creator.AddBuiltInFont(AppearanceFont.HelveticaOblique);
        var both = creator.AddBuiltInFont(AppearanceFont.HelveticaBoldOblique);
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample((hasBold, hasItalic, hasBoth) =>
        {
            var family = new PdfFontFamily(regular) { Bold = hasBold ? bold : null, Italic = hasItalic ? italic : null, BoldItalic = hasBoth ? both : null };
            var expected = family.BoldItalic ?? family.Bold ?? family.Italic ?? regular;
            return ReferenceEquals(family.Select(true, true), expected) && ReferenceEquals(family.Select(false, false), regular)
                && ReferenceEquals(family.Select(true, false), hasBold ? bold : regular) && ReferenceEquals(family.Select(false, true), hasItalic ? italic : regular);
        });
    }
}
