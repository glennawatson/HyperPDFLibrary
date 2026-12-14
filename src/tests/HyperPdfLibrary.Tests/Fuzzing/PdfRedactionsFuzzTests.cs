// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the geometry, appearance and lifetime of page redaction marks.</summary>
public sealed class PdfRedactionsFuzzTests
{
    /// <summary>The number of generated pairs of rectangles.</summary>
    private const int Samples = 32;

    /// <summary>A mark survives a read with its quadrilaterals in order and can be removed without affecting other annotations.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task MarkGeometryAndAppearanceRoundTrip() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.UInt, Gen.Bool, Gen.Bool).SampleAsync(
            static async (x, y, bits, fill, label) =>
            {
                using var document = StructureDocuments.OpenPage(string.Empty, "/Annots [null << /Subtype /Text >>]");
                PdfRectangle[] regions = [new(x, y, x + 1, y + 1), new(y, x, y + 1, x + 1)];
                var appearance = new PdfRedactionAppearance(fill ? bits & 0xFFFFFFU : null, label ? "Private" : string.Empty, label, x, 1, PdfRedactionAlignment.Right);
                var index = PdfRedactions.Add(document, 0, regions, appearance);
                var marks = new List<PdfRedaction>();
                PdfRedactions.GetAll(document, marks);
                var mark = marks.Single();
                await Assert.That(mark.AnnotationIndex).IsEqualTo(index);
                await Assert.That(mark.PageIndex).IsEqualTo(0);
                await Assert.That(mark.Regions.SequenceEqual(regions)).IsTrue();
                await Assert.That(mark.Bounds).IsEqualTo(regions[0].Union(regions[1]));
                await Assert.That(mark.Appearance).IsEqualTo(appearance);
                var detached = PdfRedactions.CreateAnnotation(document.Objects, [mark.Bounds], appearance);
                PdfRedactions.SetRegions(document.Objects, detached, regions);
                await Assert.That(PdfRedactions.GetRegions(detached).SequenceEqual(regions)).IsTrue();
                await Assert.That(() => PdfRedactions.SetRegions(document.Objects, detached, [])).Throws<ArgumentException>();
                await Assert.That(() => PdfRedactions.CreateAnnotation(document.Objects, [], appearance)).Throws<ArgumentException>();
                await Assert.That(PdfRedactions.Remove(document, 0, 1)).IsFalse();
                await Assert.That(PdfRedactions.Remove(document, 0, index)).IsTrue();
                await Assert.That(PdfRedactions.Remove(document, 0, index)).IsFalse();
                marks.Clear();
                PdfRedactions.Get(document, 0, marks);
                await Assert.That(marks.Count).IsEqualTo(0);
            },
            iter: Samples);

    /// <summary>Incomplete quadrilaterals fall back to the rectangle, or to no areas when neither is present.</summary>
    [Test]
    public void IncompleteQuadrilateralsUseTheRectangle() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (rectangle, quads) =>
            {
                var entries = $"{(rectangle ? "/Rect [0 0 1 1]" : string.Empty)} {(quads ? "/QuadPoints [0]" : string.Empty)}";
                using var document = StructureDocuments.OpenPage(string.Empty, $"/Annots [<< /Subtype /Redact {entries} >>]");
                var marks = new List<PdfRedaction>();
                PdfRedactions.GetAll(document, marks);
                var mark = marks.Single();
                return mark.Regions.Length == (rectangle ? 1 : 0) && mark.Bounds == (rectangle ? new PdfRectangle(0, 0, 1, 1) : default);
            },
            iter: Samples);
}
