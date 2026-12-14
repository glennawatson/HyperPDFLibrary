// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks annotation array edits on direct and indirect pages and arrays.</summary>
public sealed class PdfPageAnnotationsFuzzTests
{
    /// <summary>The number of generated array layouts.</summary>
    private const int Samples = 48;

    /// <summary>Replacing, promoting and removing entries preserve neighbour order and the object number of an indirect annotation.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task EditingPreservesAnnotationIdentityAndOrder() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (indirect, storedPage, size) =>
            {
                using var document = StructureDocuments.OpenPage(string.Empty, indirect ? "/Annots 4 0 R" : "/Annots [<< /Subtype /Text >>]", "[<< /Subtype /Text >>]");
                var store = document.Objects;
                var source = PdfDocumentPages.GetPage(document, 0);
                var page = storedPage ? source : new PdfPage(0, default, source.Dictionary, default);
                var write = storedPage || indirect;
                var annotation = PdfAnnotations.Create(store, KnownName.Circle, new(0, 0, size, size));
                var before = store.Size;
                await Assert.That(PdfPageAnnotations.Replace(store, page, 0, annotation)).IsEqualTo(write);
                var id = PdfPageAnnotations.MakeIndirect(store, page, 0);
                await Assert.That(id.IsValid).IsEqualTo(write);
                await Assert.That(PdfPageAnnotations.MakeIndirect(store, page, 0)).IsEqualTo(id);
                await Assert.That(PdfPageAnnotations.RemoveAt(store, page, -1)).IsFalse();
                await Assert.That(PdfPageAnnotations.Replace(store, page, -1, annotation)).IsFalse();
                await Assert.That(PdfPageAnnotations.MakeIndirect(store, page, -1).IsValid).IsFalse();
                await Assert.That(PdfPageAnnotations.AppendRange(store, page, [])).IsEqualTo(-1);
                var first = PdfPageAnnotations.AppendRange(store, page, [annotation, annotation.Clone()]);
                var last = PdfPageAnnotations.Append(store, page, annotation.Clone());
                if (!write)
                {
                    await Assert.That(first).IsEqualTo(-1);
                    await Assert.That(last).IsEqualTo(-1);
                    await Assert.That(PdfPageAnnotations.RemoveAt(store, page, 0)).IsFalse();
                    await Assert.That(store.Size).IsEqualTo(before);
                    return;
                }

                await Assert.That(first).IsEqualTo(1);
                await Assert.That(PdfPageAnnotations.Get(store, page, last)!.IsName(KnownName.Subtype, KnownName.Circle)).IsTrue();
                var lastId = PdfPageAnnotations.GetId(store, page, last);
                await Assert.That(PdfPageAnnotations.Replace(store, page, last, annotation)).IsTrue();
                await Assert.That(PdfPageAnnotations.GetId(store, page, last)).IsEqualTo(lastId);
                await Assert.That(PdfPageAnnotations.RemoveAt(store, page, first)).IsTrue();
                await Assert.That(PdfPageAnnotations.GetId(store, page, last - 1)).IsEqualTo(lastId);
                await Assert.That(PdfPageAnnotations.SetArray(store, page, new(store))).IsTrue();
                await Assert.That(PdfPageAnnotations.GetArray(store, page)!.Count).IsEqualTo(0);
            },
            iter: Samples);

    /// <summary>Queries and removals on an absent annotation array do not allocate an object. The first addition starts at index zero.</summary>
    [Test]
    public void EmptyArraysAreCreatedOnlyOnAddition() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (range, index) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var page = PdfDocumentPages.GetPage(document, 0);
                var annotation = new PdfDictionary(store);
                var before = store.Size;
                if (PdfPageAnnotations.Get(store, page, index) is not null || PdfPageAnnotations.GetId(store, page, index).IsValid
                    || PdfPageAnnotations.Replace(store, page, index, annotation) || PdfPageAnnotations.RemoveAt(store, page, index)
                    || PdfPageAnnotations.MakeIndirect(store, page, index).IsValid || store.Size != before)
                {
                    return false;
                }

                var first = range ? PdfPageAnnotations.AppendRange(store, page, [annotation]) : PdfPageAnnotations.Append(store, page, annotation);
                return first == 0 && PdfPageAnnotations.GetId(store, page, first).IsValid;
            },
            iter: Samples);
}
