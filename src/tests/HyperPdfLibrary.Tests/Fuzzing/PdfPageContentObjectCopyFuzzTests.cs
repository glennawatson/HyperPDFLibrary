// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that copying an object does not duplicate other page additions or structure links.</summary>
public sealed class PdfPageContentObjectCopyFuzzTests
{
    /// <summary>The number of page layouts to sample.</summary>
    private const int Samples = 20;

    /// <summary>The smallest page that needs heap storage to save its objects' deleted flags.</summary>
    private const int ManyObjects = 513;

    /// <summary>The moved path and the original path deleted before the move.</summary>
    private const int DeletedPaths = 2;

    /// <summary>A copy takes only the selected path from a resource-less page, even when the page holds hundreds of other unmarked paths.</summary>
    [Test]
    public void CopyPreservesUnmarkedSiblingsAndOptionalResources() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (extra, addResource) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var current = PdfDocumentPages.GetPage(doc, 0);
                var bytes = System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("0 0 1 1 re f\n", ManyObjects + extra)));
                var page = new PdfPageContent(doc, current, null, null, Matrix3x2.Identity, bytes, 0);
                using var budget = FuzzInputs.Budget();
                PdfPageContentReader.Load(page, null, budget.Token);
                if (addResource)
                {
                    PdfPageContentEditing.AddResource(page, KnownName.Properties, KnownName.P, PdfValue.FromDictionary(new(doc.Objects)));
                }

                var first = page.Objects[0];
                page.Objects[^1].Delete();
                var copy = PdfPageContentObjectCopy.CreateForm(page, first);
                var resources = copy.Dictionary.GetDictionary(KnownName.Resources)!;
                PdfPageContentObjectCopy.MoveInline(page, [first], extra == 0);
                return resources.ContainsKey(KnownName.Properties) == addResource && first.IsDeleted && page.Objects[^1].IsDeleted
                    && page.Objects.Count(static x => x.IsDeleted) == DeletedPaths && copy.DecodeToArray(budget.Token).AsSpan().IndexOf("re f"u8) >= 0;
            },
            iter: Samples);

    /// <summary>Several copies of one path each add one path, and only the original retains its marked-content ID.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task EachCopyAddsOnlyItsSelectedObject() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (id, behind, formCopy) =>
            {
                var program = string.Create(CultureInfo.InvariantCulture, $"/P << /MCID {id} >> BDC 0 0 1 1 re f EMC 2 0 1 1 re f");
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(program), null);
                var content = PdfPageContentReader.Read(doc, 0);
                var source = content.Objects[0];
                var other = content.Objects[1];
                PdfPageContentObjectCopy.MoveInline(content, [source], behind);
                var shift = Matrix3x2.CreateTranslation(id + 1, 1);
                PdfPageContentObjectCopy.CopyInline(content, other, shift);
                if (formCopy)
                {
                    PdfPageContentObjectCopy.DrawOnTop(content, other, shift);
                }
                else
                {
                    PdfPageContentObjectCopy.CopyInline(content, other, shift);
                }

                PdfPageContentApplication.Apply(content);
                var result = PdfPageContentReader.Read(doc, 0);
                const int expected = 4;
                var paths = result.Objects.OfType<PdfPathObject>().ToList();
                foreach (var form in result.Objects.OfType<PdfFormObject>())
                {
                    paths.AddRange(form.GetContent().Objects.OfType<PdfPathObject>());
                }

                var marked = paths.Where(p => p.Marks.Any(mark => mark.MarkedContentId == id)).ToArray();
                await Assert.That(paths.Count).IsEqualTo(expected);
                await Assert.That(marked.Length).IsEqualTo(1);
                await Assert.That(marked[0].Bounds).IsEqualTo(source.OriginalBounds);
                await Assert.That(paths.Count(p => p.Bounds.Left > other.Bounds.Left)).IsEqualTo(expected - 1 - 1);
            },
            iter: Samples);

    /// <summary>A copied path and its tagged siblings move in page order without moving an outer sibling.</summary>
    [Test]
    public void NestedSequencesKeepTheInnermostGroupTogether() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (behind, offset) =>
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"/P BMC /Span << /MCID {offset} >> BDC 1 0 1 1 re f 2 0 1 1 re f EMC 3 0 1 1 re f EMC");
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(text), null);
            var content = PdfPageContentReader.Read(doc, 0);
            PdfPageContentObjectCopy.MoveInline(content, [content.Objects[0]], behind);
            PdfPageContentApplication.Apply(content);
            var result = PdfPageContentReader.Read(doc, 0).Objects.OfType<PdfPathObject>().ToArray();
            var group = result.Where(p => p.Marks.Any(mark => mark.MarkedContentId == offset)).ToArray();
            return group.Length == 1 + 1 && group[0].Bounds.Left < group[1].Bounds.Left && ReferenceEquals(result[behind ? 0 : 1], group[0]);
        });
}
