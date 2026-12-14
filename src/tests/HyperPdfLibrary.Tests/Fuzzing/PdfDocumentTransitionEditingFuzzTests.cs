// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks transition and advance edits against a page obtained before the edit, after saving, and after undo.</summary>
public sealed class PdfDocumentTransitionEditingFuzzTests
{
    /// <summary>A quarter turn in degrees.</summary>
    private const int QuarterTurn = 90;

    /// <summary>The diagonal direction of a Glitter transition.</summary>
    private const int Diagonal = 315;

    /// <summary>The number of generated edits.</summary>
    private const int Samples = 32;

    /// <summary>All transition parameters applicable to the style remain available through old and new page handles.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task EditsAreVisibleWithoutReopeningThePage() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (seconds, advance, alternate) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var page = PdfDocumentPages.GetPage(doc, 0);
                var wait = advance ? (double?)seconds : null;
                PdfPageTransition[] transitions =
                [
                    new("Split", seconds, "V", "O", 0, 1, false, wait),
                    new("Blinds", seconds, "V", "I", 0, 1, false, wait),
                    new("Box", seconds, "H", "O", 0, 1, false, wait),
                    new("Glitter", seconds, "H", "I", Diagonal, 1, false, wait),
                    new("Fly", seconds, "H", "O", alternate ? -1 : QuarterTurn, seconds + 1, alternate, wait),
                    new("R", seconds, "H", "I", 0, 1, false, wait),
                ];
                foreach (var transition in transitions)
                {
                    await PdfDocumentTransitionEditing.SetTransitionAsync(doc, 0, transition, budget.Token);
                    await Assert.That(PdfDocumentViewerPreferences.GetTransition(doc, page)).IsEqualTo(transition);
                    await Assert.That(PdfDocumentViewerPreferences.GetAdvanceAfter(page)).IsEqualTo(wait);
                }

                PdfDocumentTransitionEditing.SetTransition(doc, 0, null);
                await Assert.That(PdfDocumentViewerPreferences.GetTransition(doc, page)).IsNull();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                using var reopened = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                await Assert.That(PdfDocumentViewerPreferences.GetTransition(reopened, PdfDocumentPages.GetPage(reopened, 0))).IsEqualTo(transitions[^1]);
            },
            iter: Samples);

    /// <summary>Neither presentation editor can publish an edit into a missing page object.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task MissingPageCannotReceivePresentationEdits() =>
        Gen.Byte.SampleAsync(
            static async seconds =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var valid = new PdfPageTransition("Wipe", seconds, "H", "I", QuarterTurn, 1, false, 0);
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Check missing page");
                var edits = new PdfObjectEdits(transaction, doc.Objects);
                await Assert.That(() => PdfTransitionEditor.Set(edits, default, valid)).Throws<ArgumentException>();
                await Assert.That(() => PdfMeasureEditor.SetViewports(edits, default, [])).Throws<ArgumentException>();
            },
            iter: Samples);
}
