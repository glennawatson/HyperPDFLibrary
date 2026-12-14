// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the resource lists used for conformance reports when content selects a resource by name.</summary>
public sealed class ConformanceResourcesFuzzTests
{
    /// <summary>Only a resource of the expected kind enters the list for its category. Repeated uses are counted once.</summary>
    [Test]
    public void AResourceNameIsResolvedInItsOwnCategory() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                KnownName.Font,
                KnownName.ExtGState,
                KnownName.XObject,
                KnownName.Pattern,
                KnownName.Shading,
                KnownName.ColorSpace,
                KnownName.ProcSet)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (category, defined, stream, form) =>
            {
                using var doc = StructureDocuments.Open(string.Empty, stream ? MiniPdf.Stream(form ? "/Subtype /Form" : "/Subtype /Image", string.Empty) : "<< >>");
                var uses = new ConformanceUses([], [], [], [], [], false);
                var name = doc.Objects.Names.Intern("Selected"u8);
                if (defined)
                {
                    const int selected = 4;
                    var map = new PdfDictionary(doc.Objects);
                    map.Set(name, PdfValue.FromReference(new(selected, 0)));
                    doc.Catalog.Set(category, PdfValue.FromDictionary(map));
                }

                var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
                ConformanceResources.AddUse(doc.Objects, doc.Catalog, new(category, name), uses, seen);
                ConformanceResources.AddUse(doc.Objects, doc.Catalog, new(category, name), uses, seen);
                return uses.Fonts.Count == (defined && category == KnownName.Font ? 1 : 0) && uses.GraphicsStates.Count == (defined && category == KnownName.ExtGState ? 1 : 0)
                    && uses.Images.Count == (defined && category == KnownName.XObject && stream && !form ? 1 : 0)
                    && uses.Forms.Count == (defined && category == KnownName.XObject && stream && form ? 1 : 0)
                    && uses.TilingPatterns.Count == (defined && category == KnownName.Pattern && stream ? 1 : 0);
            });

    /// <summary>Unreadable page bytes do not invent resource uses.</summary>
    [Test]
    public void AnUnreadablePageAddsNoResources() =>
        Gen.Byte.Sample(static value =>
        {
            using var doc = StructureDocuments.OpenPage(string.Empty, "/Contents 4 0 R", "null");
            const int contents = 4;
            StoreEditing.Replace(doc.Objects, new(contents, 0), PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(value)));
            using var budget = FuzzInputs.Budget();
            var uses = ConformanceResources.Read(doc, budget.Token);
            return uses.Fonts.Count == 0 && uses.Images.Count == 0 && !uses.ColorOperators;
        });
}
