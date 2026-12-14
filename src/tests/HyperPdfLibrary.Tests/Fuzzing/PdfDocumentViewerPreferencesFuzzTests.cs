// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a copy imports the source settings without its range of pages or its catalog layout.</summary>
public sealed class PdfDocumentViewerPreferencesFuzzTests
{
    /// <summary>An indirect preferences dictionary can share arrays with its source; copying never modifies those arrays.</summary>
    [Test]
    public void CopyOmitsOnlyTheSourcePageRange() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (copies, indirect, present) =>
        {
            var settings = string.Create(CultureInfo.InvariantCulture, $"<< /NumCopies {copies + 1} /HideToolbar true /PrintScaling /None /Enforce [/PrintScaling] /PrintPageRange [1 1] >>");
            var entries = present ? $"/ViewerPreferences {(indirect ? "4 0 R" : settings)}" : string.Empty;
            using var source = StructureDocuments.Open($"/PageLayout /OneColumn /PageMode /FullScreen {entries}", settings);
            using var target = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var copied = PdfDocumentViewerPreferences.CopyViewerPreferences(target, source, budget.Token);
            var original = PdfDocumentViewerPreferences.GetViewerPreferences(source);
            var result = PdfDocumentViewerPreferences.GetViewerPreferences(target);
            return copied == present && result.NumCopies == original.NumCopies && result.HideToolbar == present
                && result.PrintScaling == original.PrintScaling && result.Enforce.SequenceEqual(original.Enforce)
                && result.PrintPageRange.Length == 0 && original.PrintPageRange.Length == (present ? 1 + 1 : 0)
                && result.PageMode == "UseNone" && original.PageMode == "FullScreen" && result.PageLayout != original.PageLayout;
        });

    /// <summary>A direct page without a document or duration has no automatic advance time.</summary>
    [Test]
    public void MissingPageDurationDoesNotForceAnAdvance() =>
        Gen.Bool.Sample(static direct =>
        {
            using var doc = StructureDocuments.OpenPage(string.Empty, "/Trans << >> /Dur /invalid");
            var page = direct ? new PdfPage(0, default, new PdfDictionary(null), default) : PdfDocumentPages.GetPage(doc, 0);
            var transition = PdfDocumentViewerPreferences.GetTransition(doc, page);
            return PdfDocumentViewerPreferences.GetAdvanceAfter(page) is null && (direct ? transition is null : transition is { Style: "R", AdvanceAfter: null });
        });
}
