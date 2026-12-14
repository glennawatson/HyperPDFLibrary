// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks allocation of unique resource names without modifying a page's inherited resources.</summary>
public sealed class PageResourceEditFuzzTests
{
    /// <summary>Both inherited XObjects and newly added references keep their individual names.</summary>
    [Test]
    public void NewNamesSkipInheritedObjects() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (offset, haveResources, haveImages, haveSpaces) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var existing = store.Names.Intern("HyperInlineImage1"u8);
            var id = new PdfObjectId(offset + 1, 0);
            var other = new PdfObjectId(id.Number + 1, 0);
            var images = new PdfDictionary(store);
            images.Set(existing, PdfValue.FromReference(id));
            var source = new PdfDictionary(store);
            if (haveImages)
            {
                source.Set(KnownName.XObject, PdfValue.FromDictionary(images));
            }

            var key = store.Names.Intern("Custom"u8);
            var spaces = new PdfDictionary(store);
            spaces.Set(key, PdfValue.FromReference(id));
            if (haveSpaces)
            {
                source.Set(KnownName.ColorSpace, PdfValue.FromDictionary(spaces));
            }

            var edit = new PageResourceEdit(store, haveResources ? source : null);
            var untouched = edit.Changed is null;
            var first = edit.AddImage(other);
            var second = edit.AddImage(id);
            var written = edit.Changed!.GetDictionary(KnownName.XObject)!;
            var occupied = haveResources && haveImages;
            return untouched && first != second && !first.IsNone && (first != existing) == occupied
                && (!occupied || written.GetRaw(existing).AsReference() == id) && written.GetRaw(first).AsReference() == other && written.GetRaw(second).AsReference() == id
                && images.Count == 1 && source.ContainsKey(KnownName.XObject) == haveImages && edit.GetColorSpace(key) == (haveResources && haveSpaces ? PdfValue.FromReference(id) : PdfValue.Null);
        });
}
