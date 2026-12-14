// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Removes threads whose lists and beads are damaged.</summary>
public sealed class PdfThreadRemovalFuzzTests
{
    /// <summary>The number of generated files.</summary>
    private const int Samples = 20_000;

    /// <summary>The most entries in the thread list.</summary>
    private const int MostThreads = 3;

    /// <summary>The number of beads.</summary>
    private const int Beads = 3;

    /// <summary>The number of links each bead has: the next bead and the page.</summary>
    private const int Links = 2;

    /// <summary>The longest side of a generated bead.</summary>
    private const int Side = 3;

    /// <summary>The entries a thread list may hold.</summary>
    private static readonly string[] Entries = ["null", "7", "4 0 R", "5 0 R", "9 0 R", "3 0 R", "<< /F 6 0 R >>", "<< >>"];

    /// <summary>The objects a bead may name.</summary>
    private static readonly string[] Targets = ["null", "3 0 R", "6 0 R", "7 0 R", "8 0 R", "99 0 R"];

    /// <summary>Removing any entry ends and keeps the page.</summary>
    [Test]
    public void RemovingDamagedThreadsKeepsThePage() =>
        Gen.Select(
            Gen.Int[0, Entries.Length - 1].Array[0, MostThreads],
            Gen.Int[0, Targets.Length - 1].Array[Beads * Links],
            Gen.Int[-1, MostThreads]).Sample(
            static (entries, links, index) =>
            {
                using var document = StructureDocuments.Open(
                    $"/Threads [{string.Join(' ', Array.ConvertAll(entries, static at => Entries[at]))}]",
                    "<< /F 6 0 R >>",
                    "<< /F 7 0 R >>",
                    Bead(links, 0),
                    Bead(links, 1),
                    Bead(links, 1 + 1),
                    "<< >>");
                _ = PdfDocumentThreadEditing.RemoveThread(document, index);
                return document.PageCount == 1 && PdfDocumentPages.GetPage(document, 0).Dictionary.Count > 0;
            },
            iter: Samples);

    /// <summary>A thread is refused when any bead has no rectangle, or an empty one, and added otherwise.</summary>
    [Test]
    public void BeadsNeedARectangle() =>
        Gen.Select(Gen.Bool, Gen.Int[0, Side], Gen.Int[0, Side]).Array[1, Beads].Sample(
            static beads =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var usable = Array.TrueForAll(beads, static bead => bead.Item1 && bead.Item2 > 0 && bead.Item3 > 0);
                try
                {
                    _ = PdfDocumentThreadEditing.AddThread(
                        document,
                        null,
                        [.. beads.Select(static bead => new PdfBead(0, bead.Item1 ? new PdfRectangle(0, 0, bead.Item2, bead.Item3) : null))]);
                    return usable;
                }
                catch (ArgumentException)
                {
                    return !usable;
                }
            },
            iter: Samples);

    /// <summary>Writes a bead.</summary>
    /// <param name="links">The links of all the beads.</param>
    /// <param name="bead">The bead.</param>
    /// <returns>The object.</returns>
    private static string Bead(int[] links, int bead) =>
        $"<< /N {Targets[links[bead * Links]]} /P {Targets[links[(bead * Links) + 1]]} /R [0 0 1 1] >>";
}
