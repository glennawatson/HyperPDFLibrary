// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks isolation of an optimiser's working copy and its cached page information.</summary>
public sealed class PdfDocumentOptimizingFuzzTests
{
    /// <summary>A working copy starts with unsaved rotations but editing or closing the copy never changes the original.</summary>
    [Test]
    public void WorkingCopyIncludesOnlyEditsMadeBeforeOpening() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (changed, tagged) =>
        {
            const int quarter = 90;
            using var original = PdfDocumentReader.Open(tagged ? EditingTestDocuments.CreateStructured() : EditingTestDocuments.CreateFlat(1), null);
            if (changed)
            {
                PdfDocumentPageOperations.SetRotation(original, 0, quarter);
            }

            var rotation = PdfDocumentPages.GetPage(original, 0).Rotation;
            using (var copy = PdfDocumentOptimizing.OpenWorkingCopy(original))
            {
                if (PdfDocumentPages.GetPage(copy, 0).Rotation != rotation)
                {
                    return false;
                }

                _ = PdfDocumentTagged.GetStructureTree(copy);
                _ = PdfDocumentTagged.GetMarkedContent(copy, 0);
                PdfDocumentPageOperations.SetRotation(copy, 0, quarter + quarter);
                PdfDocumentOptimizing.RefreshAfterOptimizerEdit(copy);
                if (PdfDocumentPages.GetPage(copy, 0).Rotation != quarter + quarter || copy.State.StructureTree is not null || copy.State.MarkedContent is not null)
                {
                    return false;
                }
            }

            return PdfDocumentPages.GetPage(original, 0).Rotation == rotation;
        });
}
