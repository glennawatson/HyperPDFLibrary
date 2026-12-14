// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the metrics and streams published by the annotation font writer.</summary>
public sealed class PdfEmbeddedFontsFuzzTests
{
    /// <summary>Both the embedded bytes and the font descriptor's metrics survive the object-store round trip.</summary>
    [Test]
    public void EmbeddedProgramAndMetricsBelongToTheDescendant() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (width, unicode) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var store = document.Objects;
            var cmap = unicode ? PdfToUnicodeMaps.Write([string.Empty, "a"]) : [];
            var info = new PdfTrueTypeFontInfo("ABCDEF+Test", [width, 1], [0, width], cmap, new(0, -width, width, width))
            { Ascent = width, Descent = -width, ItalicAngle = -width, CapHeight = width };
            var font = StoreReading.GetDictionary(store, PdfEmbeddedFonts.AddTrueTypeFont(store, info))!;
            var descendant = font.GetArray(KnownName.DescendantFonts)!.GetDictionary(0)!;
            var descriptor = descendant.GetDictionary(KnownName.FontDescriptor)!;
            return font.IsName(KnownName.Subtype, KnownName.Type0)
                && (font.GetStream(KnownName.ToUnicode)?.DecodeToArray() ?? []).AsSpan().SequenceEqual(cmap)
                && descriptor.GetInt32(KnownName.Ascent) == width && descriptor.GetInt32(KnownName.Descent) == -width
                && descriptor.GetInt32(KnownName.ItalicAngle) == -width && descriptor.GetInt32(KnownName.CapHeight) == width
                && descriptor.GetStream(KnownName.FontFile2)!.DecodeToArray().AsSpan().SequenceEqual(info.FontFile);
        });
}
