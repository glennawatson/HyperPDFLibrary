// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font weight and flag inheritance in simple and composite fonts.</summary>
public sealed class TextFontFactsFuzzTests
{
    /// <summary>An immediate descriptor takes precedence; a missing one falls back to a descendant and then to defaults.</summary>
    [Test]
    public void DescriptorWeightFollowsTheFontHierarchy() => Gen.Select(Gen.Bool, Gen.Bool).Sample(static (direct, forcedBold) =>
    {
        using var document = TextTestDocument.Open(TextTestDocument.Create(string.Empty).ToBytes());
        var root = new PdfDictionary(document.Objects);
        root.Set(KnownName.BaseFont, PdfValue.FromName(document.Objects.Names.Intern("Book-Italic")));
        root.Set(KnownName.DescendantFonts, PdfValue.FromArray(new(null, [PdfValue.Null])));
        var italic = TextFontFacts.Read(new TextTestFont(root, false, false));
        var descendant = new PdfDictionary(null);
        var descriptor = new PdfDictionary(null);
        root.Set(KnownName.DescendantFonts, PdfValue.FromArray(new(null, [PdfValue.FromDictionary(descendant)])));
        var plain = TextFontFacts.Read(new TextTestFont(root, false, false));
        descriptor.Set(KnownName.FontWeight, PdfValue.FromInteger(ParsedFontName.BoldWeight));
        descendant.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        if (direct)
        {
            var own = new PdfDictionary(null);
            own.Set(KnownName.FontWeight, PdfValue.FromInteger(ParsedFontName.LightWeight));
            root.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(own));
        }

        var facts = TextFontFacts.Read(new TextTestFont(root, false, forcedBold));
        var expected = forcedBold || !direct ? ParsedFontName.BoldWeight : ParsedFontName.LightWeight;
        return (italic.Flags & FontFlags.Italic) != 0 && plain.Weight == ParsedFontName.NormalWeight && facts.Weight == expected;
    });
}
