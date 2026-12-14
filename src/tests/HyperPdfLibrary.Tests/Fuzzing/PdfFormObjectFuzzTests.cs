// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the editable content shared by readers of a form, its resources, clip chain and recursion limit.</summary>
public sealed class PdfFormObjectFuzzTests
{
    /// <summary>Upper bound on generated document layouts.</summary>
    private const int Samples = 32;

    /// <summary>Draws the form under its resource name.</summary>
    private const string DrawForm = "/F Do";

    /// <summary>Each form clip inherits the outer clipping path and intersects it with its own transformed box.</summary>
    [Test]
    public void EditorsShareOnlyThePublishedFormContent() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (ownResources, hasBox, clipped, offset) =>
            {
                var resources = ownResources ? "/Resources << /ProcSet [/PDF] >>" : string.Empty;
                var box = hasBox ? "/BBox [0 0 2 2]" : string.Empty;
                var outer = clipped ? "0 0 1 1 re W n /F Do" : DrawForm;
                using var doc = StructureDocuments.OpenPage(
                    string.Empty,
                    "/Resources << /XObject << /F 5 0 R >> >> /Contents 4 0 R",
                    MiniPdf.Stream(string.Empty, outer),
                    MiniPdf.Stream($"/Subtype /Form {box} {resources} /Matrix [1 0 0 1 1 0]", "0 0 1 1 re f"));
                var parent = PdfDocumentPageContent.GetPageContent(doc, 0);
                var form = (PdfFormObject)parent.Objects.Single();
                if (form.IsModified || form.Kind != PdfPageObjectKind.Form || form.Name != doc.Objects.Names.Intern("F"u8))
                {
                    return false;
                }

                var concurrent = PdfPageContentReader.ReadForm(parent, form);
                var nested = form.GetContent();
                if (!ReferenceEquals(form.PublishContent(concurrent), nested) || !ReferenceEquals(form.GetContent(), nested)
                    || ReferenceEquals(parent.Resources, nested.Resources) == ownResources || form.IsModified)
                {
                    return false;
                }

                var path = nested.Objects.Single();
                if (path.IsClipped != (clipped || hasBox) || path.ClipPaths.Count != (clipped ? 1 : 0) + (hasBox ? 1 : 0))
                {
                    return false;
                }

                var leaf = hasBox ? path.ClipPaths[^1] : null;
                if (leaf is not null && (leaf.EvenOdd || leaf.Bounds != form.Bounds || leaf.Matrix != form.FormMatrix || leaf.Segments[0].Kind != PdfPathSegmentKind.Rectangle))
                {
                    return false;
                }

                path.SetOpacity((float)offset / byte.MaxValue);
                path.Delete();
                if (!form.IsModified)
                {
                    return false;
                }

                form.Delete();
                return form.IsModified && PdfPageContentEditing.IsModified(parent) && !ReferenceEquals(nested, concurrent);
            },
            iter: Samples);

    /// <summary>A self-referencing form is parsed lazily up to the documented depth and does not consume the call stack.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task NestedFormsStopAtTheDepthLimit() =>
        Gen.Bool.SampleAsync(static async ownResources =>
        {
            var resources = ownResources ? "/Resources << /XObject << /F 5 0 R >> >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Contents 4 0 R /Resources << /XObject << /F 5 0 R >> >>",
                MiniPdf.Stream(string.Empty, DrawForm),
                MiniPdf.Stream($"/Subtype /Form /Matrix [1] {resources}", DrawForm));
            using var budget = FuzzInputs.Budget();
            var level = await PdfPageContentReader.ReadAsync(doc, 0, budget.Token);
            for (var i = 0; i < PdfPageContentReader.MaxFormDepth; i++)
            {
                level = ((PdfFormObject)level.Objects.Single()).GetContent();
            }

            var last = (PdfFormObject)level.Objects.Single();
            await Assert.That(() => last.GetContent()).Throws<InvalidOperationException>();
            await Assert.That(static () => new PdfFormObject().GetContent()).Throws<InvalidOperationException>();
            await Assert.That(last.IsModified).IsFalse();
        });
}
