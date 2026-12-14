// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks filter abbreviation order and image dimensions in page content objects.</summary>
public sealed class PageContentParseXObjectsFuzzTests
{
    /// <summary>Filter arrays keep their order and unknown filters keep their original names, whether or not there is a chain.</summary>
    [Test]
    public void AbbreviationsExpandWithoutDroppingFilters() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (reverse, size) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            KnownName[] shortNames = [KnownName.AHx, KnownName.A85, KnownName.LZW, KnownName.Fl, KnownName.RL, KnownName.CCF, KnownName.DCT, KnownName.JPXDecode];
            KnownName[] full =
            [
                KnownName.ASCIIHexDecode, KnownName.ASCII85Decode, KnownName.LZWDecode, KnownName.FlateDecode,
                KnownName.RunLengthDecode, KnownName.CCITTFaxDecode, KnownName.DCTDecode, KnownName.JPXDecode,
            ];
            if (reverse)
            {
                Array.Reverse(shortNames);
                Array.Reverse(full);
            }

            var filters = PdfValue.FromArray(new(store, shortNames.Select(static x => PdfValue.FromName(x)).ToArray()));
            var dict = new PdfDictionary(store);
            dict.Set(KnownName.IM, PdfValue.FromBoolean(reverse));
            dict.Set(KnownName.F, filters);
            dict.Set(KnownName.H, PdfValue.FromInteger(size));
            var state = new PageContentParseScratch().Parser;
            var owner = new PdfPageContent(doc, null, null, null, Matrix3x2.Identity, [], 0);
            state.Bind(owner, [], null, Matrix3x2.Identity, null);
            PageContentParseXObjects.AddInlineImage(state, dict, []);
            var image = (PdfImageObject)state.Objects.Single();
            return image.Height == size && image.IsInline && image.IsMask == reverse && image.BitsPerComponent == (reverse ? 1 : PageContentParseXObjects.DefaultBits)
                && image.Filters.Select(static n => n.ToKnownName()).SequenceEqual(full) && PageContentParseXObjects.ReadFilters(PdfValue.FromName(shortNames[0]))[0].Is(full[0])
                && PageContentParseXObjects.ReadFilters(default).Length == 0;
        });
}
