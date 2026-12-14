// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Edits outlines whose links loop, lead nowhere or lead to the wrong object.</summary>
public sealed class PdfOutlineDamageFuzzTests
{
    /// <summary>The catalog entry naming the outline root.</summary>
    private const string OutlineEntry = "/Outlines 4 0 R";

    /// <summary>The number of generated files.</summary>
    private const int Samples = 20_000;

    /// <summary>The object number of the outline root.</summary>
    private const int Root = 4;

    /// <summary>The number of outline entries.</summary>
    private const int Items = 4;

    /// <summary>The number of links each entry and the root have.</summary>
    private const int Links = 5;

    /// <summary>The number of different edits.</summary>
    private const int Edits = 6;

    /// <summary>The most edits made to one file.</summary>
    private const int MostEdits = 4;

    /// <summary>More levels than an outline may have.</summary>
    private const int TooDeep = 70;

    /// <summary>The number of depths tried.</summary>
    private const int DeepSamples = 200;

    /// <summary>The objects a link may name: nothing, a page, the root, each entry, and a missing object.</summary>
    private static readonly string[] Targets = [string.Empty, "3 0 R", "4 0 R", "5 0 R", "6 0 R", "7 0 R", "8 0 R", "99 0 R"];

    /// <summary>The catalog entries that lead to the outline.</summary>
    private static readonly string[] Catalogs = [string.Empty, OutlineEntry, "/Outlines 99 0 R", "/Outlines << /First 5 0 R /Last 6 0 R >>"];

    /// <summary>The counts an entry may claim.</summary>
    private static readonly string[] Counts = [string.Empty, "/Count 3", "/Count -2"];

    /// <summary>Every edit of a damaged outline ends and leaves the page in place.</summary>
    [Test]
    public void EditsOfDamagedOutlinesEnd() =>
        Gen.Select(
            Gen.Int[0, Catalogs.Length - 1],
            Gen.Int[0, Targets.Length - 1].Array[(Items + 1) * Links],
            Gen.Int[0, Counts.Length - 1].Array[Items],
            Gen.Select(Gen.Int[0, Edits - 1], Gen.Int[0, Items + 1], Gen.Int[0, Items + 1], Gen.Int[-1, Items]).Array[1, MostEdits]).Sample(
            static (catalog, links, counts, edits) =>
            {
                using var document = Build(catalog, links, counts);
                foreach (var edit in edits)
                {
                    Apply(document, edit.Item1, new(edit.Item2 + Root, 0), new(edit.Item3 + Root, 0), edit.Item4);
                }

                return document.PageCount == 1;
            },
            iter: Samples);

    /// <summary>Appending to a list with no usable /Last stops where the list loops back on itself.</summary>
    [Test]
    public void AppendingToALoopingListEnds() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(string.Empty, "/Next 5 0 R", "/Next 6 0 R")),
            Gen.Const(shape.Pick(string.Empty, "/Last 99 0 R")),
            Gen.Char['a', 'z'].Array[0, Items])).Sample(static (end, last, title) =>
        {
            using var document = StructureDocuments.Open(
                OutlineEntry,
                $"<< /First 5 0 R {last} >>",
                $"<< /Title ({new string(title)}) /Parent 4 0 R /Next 6 0 R >>",
                $"<< /Title (b) /Parent 4 0 R /Prev 5 0 R {end} >>");
            _ = PdfDocumentOutlineEditing.AddBookmark(document, default, new("new", PdfBookmarkTarget.Nowhere));
            return document.PageCount == 1;
        });

    /// <summary>A bookmark moves to the root or beside another, but not into itself or below itself.</summary>
    [Test]
    public void ABookmarkCannotMoveIntoItself() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Range(0, 1)),
            Gen.Const(shape.Range(-1, 1)),
            Gen.Int[0, Items])).Sample(static (moved, target, index) =>
        {
            using var document = StructureDocuments.Open(
                OutlineEntry,
                "<< /First 5 0 R /Last 5 0 R /Count 2 >>",
                "<< /Title (a) /Parent 4 0 R /First 6 0 R /Last 6 0 R /Count 1 >>",
                "<< /Title (b) /Parent 5 0 R >>");
            var parent = target < 0 ? default : new PdfObjectId(Root + 1 + target, 0);
            try
            {
                PdfDocumentOutlineEditing.MoveBookmark(document, new(Root + 1 + moved, 0), parent, index);
            }
            catch (ArgumentException)
            {
                // Into itself, or the parent's own entry below it.
                return target == moved || (moved == 0 && target == 1);
            }

            return target < 0 || (moved == 1 && target == 0);
        });

    /// <summary>Bookmarks nested past the limit are refused, and a file nested past it is counted as far as the limit.</summary>
    /// <param name="cancellationToken">Cancels counting.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OutlinesStopAtTheDepthLimit(CancellationToken cancellationToken) =>
        Gen.Int[1, TooDeep].SampleAsync(
            async depth =>
            {
                var spec = new PdfBookmarkSpec("leaf", PdfBookmarkTarget.Nowhere);
                for (var i = 1; i < depth; i++)
                {
                    spec = spec with { Children = [spec] };
                }

                var objects = new string[depth + 1];
                objects[0] = "<< /First 5 0 R >>";
                for (var i = 1; i <= depth; i++)
                {
                    var child = i < depth ? string.Create(CultureInfo.InvariantCulture, $"/First {Root + i + 1} 0 R") : string.Empty;
                    objects[i] = string.Create(CultureInfo.InvariantCulture, $"<< /Title (a) /Parent {Root + i - 1} 0 R {child} >>");
                }

                using var document = StructureDocuments.Open(OutlineEntry, objects);
                var repaired = await PdfDocumentOutlineEditing.RepairBookmarkCountsAsync(document, cancellationToken);
                try
                {
                    _ = PdfDocumentOutlineEditing.AddBookmark(document, default, spec);
                }
                catch (ArgumentException)
                {
                    return depth > PdfDocumentNavigation.MaxOutlineDepth && repaired > 0;
                }

                return depth <= PdfDocumentNavigation.MaxOutlineDepth && (depth == 1 || repaired > 0);
            },
            iter: DeepSamples);

    /// <summary>Writes a one page file with a generated outline.</summary>
    /// <param name="catalog">The catalog entry.</param>
    /// <param name="links">The links of the root and of each entry.</param>
    /// <param name="counts">The count each entry claims.</param>
    /// <returns>The document.</returns>
    private static PdfDocument Build(int catalog, int[] links, int[] counts)
    {
        var objects = new string[Items + 1];
        objects[0] = $"<< {Link("First", links[0])} {Link("Last", links[1])} /Count 2 >>";
        for (var i = 0; i < Items; i++)
        {
            var at = (i + 1) * Links;
            objects[i + 1] = $"<< /Title (entry) {Link("Parent", links[at])} {Link("Prev", links[at + 1])} {Link("Next", links[at + 1 + 1])} "
                + $"{Link("First", links[at + Links - 1 - 1])} {Link("Last", links[at + Links - 1])} {Counts[counts[i]]} >>";
        }

        return StructureDocuments.Open(Catalogs[catalog], objects);
    }

    /// <summary>Writes a link, or nothing.</summary>
    /// <param name="key">The key.</param>
    /// <param name="target">The target's position in the list.</param>
    /// <returns>The entry.</returns>
    private static string Link(string key, int target) => Targets[target].Length == 0 ? string.Empty : $"/{key} {Targets[target]}";

    /// <summary>Makes one edit; an object that is not a bookmark is refused.</summary>
    /// <param name="document">The document.</param>
    /// <param name="edit">The kind of edit.</param>
    /// <param name="first">The entry edited.</param>
    /// <param name="second">The other entry.</param>
    /// <param name="index">A position.</param>
    private static void Apply(PdfDocument document, int edit, PdfObjectId first, PdfObjectId second, int index)
    {
        try
        {
            switch (edit)
            {
                case 0:
                {
                    PdfDocumentOutlineEditing.RemoveBookmark(document, first);
                    break;
                }

                case 1:
                {
                    PdfDocumentOutlineEditing.MoveBookmark(document, first, second.Number == Root ? default : second, index);
                    break;
                }

                case 1 + 1:
                {
                    _ = PdfDocumentOutlineEditing.AddBookmark(document, first.Number == Root ? default : first, index < 0 ? int.MaxValue : index, new("new", PdfBookmarkTarget.Nowhere));
                    break;
                }

                case Edits - 1 - 1 - 1:
                {
                    _ = PdfDocumentOutlineEditing.AddBookmark(document, default, new("last", PdfBookmarkTarget.Nowhere));
                    break;
                }

                case Edits - 1 - 1:
                {
                    PdfDocumentOutlineEditing.SetBookmarkOpen(document, first, index < 0);
                    break;
                }

                default:
                {
                    _ = PdfDocumentOutlineEditing.RepairBookmarkCounts(document, CancellationToken.None);
                    break;
                }
            }
        }
        catch (ArgumentException)
        {
            // The entry is not reachable from the outline root.
        }
    }
}
