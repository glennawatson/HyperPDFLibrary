// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Editing;
using HyperPdfLibrary.Tests.Writing;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the structures belonging to selected pages survive insertion and extraction.</summary>
public sealed class PdfCarryContextFuzzTests
{
    /// <summary>The number of independently ordered copies.</summary>
    private const int Copies = 24;

    /// <summary>Page-relative links point to the selected targets, including when target names clash with an existing book.</summary>
    [Test]
    public void CopiesKeepOnlySelectedTargets() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (insert, clash, both, reverse) =>
            {
                using var source = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
                using var target = PdfDocumentReader.Open(clash ? CarryTestDocuments.CreateBook() : EditingTestDocuments.CreateFlat(1), null);
                var first = reverse ? 1 : 0;
                int[] order = both ? [first, 1 - first] : [first];
                var offset = insert ? target.PageCount : 0;
                using var budget = FuzzInputs.Budget();
                byte[] file;
                if (insert)
                {
                    PdfDocumentPageOperations.InsertPages(target, offset, source, order, new(), budget.Token);
                    file = PdfIncrementalWriter.Save(target.Objects);
                }
                else
                {
                    file = PdfDocumentPageOperations.ExtractPages(source, order, new(), budget.Token);
                }

                using var result = PdfDocumentReader.Open(file, null);
                for (var i = 0; i < order.Length; i++)
                {
                    var links = CarryTestDocuments.LinkPages(result, offset + i);
                    var expected = both ? CarryTestDocuments.LinkPages(source, order[i]).Select(page => offset + Array.IndexOf(order, page)).ToArray() : [];
                    if (!links.SequenceEqual(expected) || !WidgetsMatch(source, result, order[i], offset + i, insert && clash))
                    {
                        return false;
                    }
                }

                return result.PageCount == offset + order.Length && WritingTestDocuments.CountMissing(result.Objects) == 0;
            },
            iter: Copies);

    /// <summary>Compares the full field names after accounting for top-level name collisions.</summary>
    /// <param name="source">The book that supplied the fields.</param>
    /// <param name="result">The saved copy.</param>
    /// <param name="from">The source page.</param>
    /// <param name="to">The destination page.</param>
    /// <param name="rename">Whether each top-level field already exists in the destination.</param>
    /// <returns>Whether the field paths match in annotation order.</returns>
    private static bool WidgetsMatch(PdfDocument source, PdfDocument result, int from, int to, bool rename)
    {
        var expected = CarryTestDocuments.WidgetNames(source, from);
        if (rename)
        {
            for (var i = 0; i < expected.Length; i++)
            {
                var dot = expected[i].IndexOf('.', StringComparison.Ordinal);
                expected[i] = dot < 0 ? $"{expected[i]}_1" : expected[i].Insert(dot, "_1");
            }
        }

        return expected.SequenceEqual(CarryTestDocuments.WidgetNames(result, to));
    }
}
