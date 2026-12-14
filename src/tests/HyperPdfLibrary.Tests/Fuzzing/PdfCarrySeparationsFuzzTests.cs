// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that copy and deletion preserve plate membership without referring to dropped or repeated pages.</summary>
public sealed class PdfCarrySeparationsFuzzTests
{
    /// <summary>The number of separately saved plate selections.</summary>
    private const int Samples = 24;

    /// <summary>The number of page selections tried.</summary>
    private const int Selections = 600;

    /// <summary>The most blank or unrelated pages.</summary>
    private const int MostOthers = 3;

    /// <summary>The object number of the first page.</summary>
    private const int FirstPage = 3;

    /// <summary>Only the first selected copy of each plate stays linked, in the group's original colourant order.</summary>
    [Test]
    public void CopiedMembershipMatchesTheSelectedPlates() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (second, repeat, partial, reportChanges) =>
            {
                using var doc = PdfDocumentReader.Open(SeparationPdf.CreatePreseparated(), null);
                var group = second ? SeparationPdf.SecondGroup : SeparationPdf.FirstGroup;
                var colors = second ? SeparationPdf.SecondColorants : SeparationPdf.FirstColorants;
                var selected = partial ? group[1..] : group;
                int[] order = repeat ? [selected[^1], .. selected, SeparationPdf.OrdinaryPage] : [.. selected.Reverse(), SeparationPdf.OrdinaryPage];
                var report = reportChanges ? new PdfPageEditReport() : null;
                using var budget = FuzzInputs.Budget();
                using var copy = PdfDocumentReader.Open(PdfDocumentPageOperations.ExtractPages(doc, order, report, budget.Token), null);
                var info = PdfDocumentSeparations.GetSeparations(copy);
                var plates = info.Groups.Single().Separations;
                var changes = report?.SeparationChanges;
                return info.Findings.Length == 0 && plates.Select(static page => page.PageIndex).SequenceEqual(selected.Select(page => Array.IndexOf(order, page)))
                    && plates.Select(static page => page.Colorant).SequenceEqual(partial ? colors[1..] : colors)
                    && (changes is null || (partial || repeat
                        ? changes.Single() == new PdfSeparationChange(second ? 1 : 0, group.Length, selected.Length, repeat ? 1 : 0)
                        : changes.Count == 0));
            },
            iter: Samples);

    /// <summary>Deleting one plate, or the entire printed page, leaves no findings and reports only partial removals.</summary>
    [Test]
    public void DeletedGroupsContainOnlySurvivingColorants() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Int[0, SeparationPdf.ColorantsPerPage - 1],
            Gen.Const(shape.Flag()))).Sample(
            static (whole, index, record) =>
            {
                using var doc = PdfDocumentReader.Open(SeparationPdf.CreatePreseparated(), null);
                var report = record ? new PdfPageEditReport() : null;
                PdfDocumentPageOperations.DeletePages(doc, whole ? SeparationPdf.FirstGroup : [index], report);
                var info = PdfDocumentSeparations.GetSeparations(doc);
                var colors = info.Groups[0].Separations.Select(static page => page.Colorant);
                var expected = whole ? SeparationPdf.SecondColorants : SeparationPdf.FirstColorants.Where((_, i) => i != index).ToArray();
                return info.Findings.Length == 0 && colors.SequenceEqual(expected) && (report is null || report.SeparationChanges.Count == (whole ? 0 : 1));
            },
            iter: Samples);

    /// <summary>A copy reports how many pages of a group it kept, down to none, and says nothing when it kept them all.</summary>
    /// <param name="cancellationToken">Cancels copying.</param>
    [Test]
    public void TheReportSaysHowMuchOfAGroupWasKept(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, SeparationPdf.FirstColorants.Length], Gen.Int[0, MostOthers], Gen.Int[0, MostOthers], Gen.UInt).Sample(
            (plates, spare, others, mask) =>
            {
                // The plates come first, then pages the group lists that name no colourant, then pages outside it. A group
                // lists at least two pages.
                var listed = plates + (plates == 1 ? spare + 1 : spare);
                var pages = listed + others;
                var list = SeparationPdf.Kids(FirstPage, listed);
                var entries = Enumerable.Range(0, pages)
                    .Select(i => i < listed ? $"/Pages [{list}]{(i < plates ? $" /DeviceColorant /{SeparationPdf.FirstColorants[i]}" : string.Empty)}" : null)
                    .ToArray();
                var picked = Enumerable.Range(0, pages).Where(i => (mask & (1U << i)) != 0).DefaultIfEmpty(pages - 1).ToArray();
                using var document = PdfDocumentReader.Open(SeparationPdf.CreatePages(entries), null);
                var report = new PdfPageEditReport();
                _ = PdfDocumentPageOperations.ExtractPages(document, picked, report, cancellationToken);
                var kept = picked.Count(i => i < plates);
                var dropped = picked.Count(i => i >= plates && i < listed);
                var changes = report.SeparationChanges.Where(static change => change.Group == 0).ToArray();

                // A page listed without a colourant still counts as part of its group, but is never kept.
                return kept + dropped == 0 || kept == listed
                    ? changes.Length == 0
                    : changes is [var change] && change.KeptPages == kept;
            },
            iter: Selections);

    /// <summary>Unusable colourants are dropped on copy and after a deletion; a broken dictionary is reported separately.</summary>
    [Test]
    public void InvalidColorantsCannotLeaveDanglingMembers() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (copy, matches) =>
        {
            const string members = "/Pages [4 0 R 5 0 R 6 0 R]";
            string?[] entries =
            [
                "/DeviceColorant /Black",
                $"{members} /DeviceColorant /Cyan /ColorSpace [/Separation /{(matches ? "Cyan" : "Unknown")} /DeviceGray 0]",
                members,
                $"{members} /DeviceColorant /Black",
            ];
            using var doc = PdfDocumentReader.Open(SeparationPdf.CreatePages(entries), null);
            var report = new PdfPageEditReport();
            if (copy)
            {
                using var budget = FuzzInputs.Budget();
                using var saved = PdfDocumentReader.Open(PdfDocumentPageOperations.ExtractPages(doc, [0, 1, entries.Length - 1 - 1], report, budget.Token), null);
                var info = PdfDocumentSeparations.GetSeparations(saved);
                return info.Findings.Length == 0 && info.Groups.Single().Separations.Single().Colorant == "Cyan"
                    && report.SeparationChanges.Any(static change => change.Group == -1 && change.UnlinkedPages == 1);
            }

            PdfDocumentPageOperations.DeletePages(doc, [0, entries.Length - 1], report);
            var kept = PdfDocumentSeparations.GetSeparations(doc);
            return kept.Findings.Length == 0 && kept.Groups.Single().Separations.Single().Colorant == "Cyan"
                && report.SeparationChanges.Single().UnlinkedPages == 1;
        });
}
