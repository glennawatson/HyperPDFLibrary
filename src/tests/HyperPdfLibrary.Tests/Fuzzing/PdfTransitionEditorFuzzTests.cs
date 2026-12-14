// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the allowed transition values and the state of the page after a rejected edit.</summary>
public sealed class PdfTransitionEditorFuzzTests
{
    /// <summary>The diagonal direction allowed for Glitter but not Fly effects.</summary>
    private const int Diagonal = 315;

    /// <summary>The number of generated transitions.</summary>
    private const int Samples = 50;

    /// <summary>Unwritable PDF numbers and invalid style settings leave the installed transition unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task InvalidSettingsLeaveOriginalTransitionIntact() =>
        Gen.Select(Gen.Byte, Gen.OneOf(double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1D)).SampleAsync(
            static async (duration, invalidNumber) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var valid = new PdfPageTransition("Fly", duration, "H", "I", 0, 1, true, duration);
                PdfDocumentTransitionEditing.SetTransition(document, 0, valid);
                PdfPageTransition[] invalid =
                [
                    valid with { Duration = invalidNumber },
                    valid with { AdvanceAfter = invalidNumber },
                    valid with { Scale = invalidNumber },
                    valid with { Scale = 0 },
                    valid with { Dimension = "X" },
                    valid with { Motion = "V" },
                    valid with { Direction = Diagonal },
                    valid with { Direction = 1 },
                    valid with { Style = "Missing" },
                ];
                foreach (var transition in invalid)
                {
                    await Assert.That(() => PdfDocumentTransitionEditing.SetTransition(document, 0, transition)).Throws<ArgumentException>();
                    await Assert.That(PdfDocumentViewerPreferences.GetTransition(document, PdfDocumentPages.GetPage(document, 0))).IsEqualTo(valid);
                }
            },
            iter: Samples);
}
