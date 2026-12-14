// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks measurement fields and the order of raw viewport coordinates after edits and undo.</summary>
public sealed class PdfMeasureEditorFuzzTests
{
    /// <summary>The number of generated viewports.</summary>
    private const int Samples = 24;

    /// <summary>Measure data is visible through the same page handle, including a box stored in reverse order.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task RectilinearMeasuresRetainCoordinatesAndUnits() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(
            static async (offset, raw, separateY) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var page = PdfDocumentPages.GetPage(doc, 0);
                var box = new PdfRectangle(offset, 0, offset + 1, 1);
                var format = new PdfNumberFormat("mm", offset + 1, "F", 1, true, ",", ".", "(", ")", "P");
                var measure = new PdfMeasure("RL", "1 mm = 1 mm", [format], separateY ? [format] : [], [format], [format], [], [], separateY ? [offset, 0] : [], offset + 1, null);
                var input = new PdfViewport(box, raw ? "interval" : null, measure) { BoundingBox = raw ? [box.Right, 1, box.Left, 0] : [] };
                await PdfDocumentTransitionEditing.SetViewportsAsync(doc, 0, [new(box, null, null), input], budget.Token);
                var views = PdfDocumentMeasure.GetViewports(doc, page);
                var result = views[^1];
                await Assert.That(views[0].Measure).IsNull();
                await Assert.That(result.Name).IsEqualTo(input.Name);
                await Assert.That(result.Bounds).IsEqualTo(box);
                await Assert.That(result.BoundingBox).IsEquivalentTo(raw ? input.BoundingBox : [box.Left, 0, box.Right, 1]);
                await Assert.That(result.Measure!.X.Single()).IsEqualTo(format);
                await Assert.That(result.Measure.YToXRatio).IsEqualTo(separateY ? measure.YToXRatio : 1);
                await Assert.That(result.Measure.Origin).IsEquivalentTo(measure.Origin);
                PdfDocumentTransitionEditing.SetViewports(doc, 0, []);
                await Assert.That(await PdfDocumentMeasure.GetViewportsAsync(doc, 0, budget.Token)).IsEmpty();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That(PdfDocumentMeasure.GetViewports(doc, page)[^1].Measure!.Area.Single()).IsEqualTo(format);
            },
            iter: Samples);

    /// <summary>Incomplete scales, non-finite coordinates and unsupported measures do not leave a partly written viewport.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task RejectedMeasurementsDoNotReachThePage() =>
        Gen.Select(Gen.Bool, Gen.Byte).SampleAsync(
            static async (negative, seed) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var format = new PdfNumberFormat("m", 1, "D", 1, false, ",", ".", " ", " ", "S");
                var measure = new PdfMeasure("RL", "1:1", [format], [], [format], [format], [], [], [], 1, null);
                var box = new PdfViewport(new(0, 0, seed + 1, 1), null, measure);
                var bad = negative ? double.NegativeInfinity : double.PositiveInfinity;
                PdfMeasure[] invalid =
                [
                    measure with { Subtype = "GEO" }, measure with { Geo = new(null, null, null, [], [], [], []) },
                    measure with { Ratio = null }, measure with { X = [] }, measure with { Distance = [] }, measure with { Area = [] },
                    measure with { X = [format with { Conversion = bad }] }, measure with { X = [format with { Unit = string.Empty }] },
                    measure with { X = [format with { Format = "invalid" }] }, measure with { Origin = [0] }, measure with { Origin = [0, bad] },
                    measure with { Y = [format], YToXRatio = bad },
                ];
                foreach (var invalidMeasure in invalid)
                {
                    await Assert.That(() => PdfDocumentTransitionEditing.SetViewports(doc, 0, [box with { Measure = invalidMeasure }])).Throws<ArgumentException>();
                }

                PdfViewport[] invalidBoxes =
                [
                    box with { Bounds = null }, box with { Bounds = new(0, 0, float.PositiveInfinity, 1) }, box with { Bounds = new(0, 0, 1, float.PositiveInfinity) },
                    box with { BoundingBox = [0, 0, 0, 1] }, box with { BoundingBox = [0, 0, 1, 0] }, box with { BoundingBox = [bad, 0, 1, 1] },
                ];
                foreach (var invalidBox in invalidBoxes)
                {
                    await Assert.That(() => PdfDocumentTransitionEditing.SetViewports(doc, 0, [invalidBox])).Throws<ArgumentException>();
                }

                await Assert.That(PdfDocumentMeasure.GetViewports(doc, PdfDocumentPages.GetPage(doc, 0))).IsEmpty();
            },
            iter: Samples);
}
