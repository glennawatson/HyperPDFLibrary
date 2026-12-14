// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a repaired box has the same normalized coordinates as the original and is not reported again.</summary>
public sealed class PageBoxesFuzzTests
{
    /// <summary>Swaps of either axis are repairable; missing coordinates and flat boxes are not.</summary>
    [Test]
    public void CorrectionAndDiagnosticsAgree() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (swapX, swapY, extra) =>
        {
            using var budget = FuzzInputs.Budget();
            var diagnostics = new List<PdfDiagnostic>();
            var context = new PdfOpenContext(diagnostics.Add, null, budget.Token);
            var page = new PdfDictionary(null);
            var width = extra + 1;
            const KnownName key = KnownName.MediaBox;
            PdfPage.ReportFaults(page, default);
            if (PageBoxes.Inspect(page, key) != PageBoxes.BoxState.Missing)
            {
                return false;
            }

            PdfValue[] invalid = [PdfValue.FromInteger(1), PdfValue.FromArray(PdfArray.FromNumbers(null, [1, 0])), PdfValue.FromArray(PdfArray.FromNumbers(null, [0, 0, 1, 0]))];
            foreach (var value in invalid)
            {
                page.Set(key, value);
                if (PageBoxes.Inspect(page, key) != PageBoxes.BoxState.Unusable || PageBoxes.Corrected(page, key) is not null)
                {
                    return false;
                }
            }

            page.Set(key, PdfValue.FromArray(PdfArray.FromNumbers(null, [swapX ? width : 0, swapY ? 1 : 0, swapX ? 0 : width, swapY ? 0 : 1])));
            PageBoxes.Report(page, 1, context);
            var corrected = PageBoxes.Corrected(page, key);
            return swapX || swapY
                ? diagnostics is [{ Code: PdfDiagnosticCode.BadPageBox, ObjectNumber: 1 }] && PdfRectangle.TryFromArray(corrected, out var rect) && rect == new PdfRectangle(0, 0, width, 1)
                : corrected is null && diagnostics.Count == 0 && PageBoxes.Inspect(page, key) == PageBoxes.BoxState.Valid;
        });
}
