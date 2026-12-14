// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks printed sheet lookup for single separation pages interleaved with composite pages.</summary>
public sealed class PdfDocumentSeparationsFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 100;

    /// <summary>The maximum number of pages in a generated job.</summary>
    private const int MaxPages = 12;

    /// <summary>Object number of the first page in the separation fixture.</summary>
    private const int FirstPage = 3;

    /// <summary>Extracting part of a printed sheet links only the copies that remain.</summary>
    /// <param name="cancellationToken">Cancels the extraction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task PartialExtractionReportsSurvivingColorants(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, SeparationPdf.ColorantsPerPage - 1], Gen.Bool).SampleAsync(
            async (count, reverse) =>
            {
                var selected = SeparationPdf.FirstGroup[..count];
                if (reverse)
                {
                    Array.Reverse(selected);
                }

                var report = new PdfPageEditReport();
                using var source = PdfDocumentReader.Open(SeparationPdf.CreatePreseparated(), null);
                var bytes = await PdfDocumentPageEditing.ExtractPagesAsync(source, selected, report, cancellationToken);
                using var copy = PdfDocumentReader.Open(bytes, null);
                var info = PdfDocumentSeparations.GetSeparations(copy);
                await Assert.That(info.Findings).IsEmpty();
                var change = report.SeparationChanges.Single();
                await Assert.That(change.Group).IsEqualTo(0);
                await Assert.That(change.GroupPages).IsEqualTo(SeparationPdf.ColorantsPerPage);
                await Assert.That(change.UnlinkedPages).IsEqualTo(0);
                await Assert.That(change.KeptPages).IsEqualTo(count);
                for (var index = 0; index < selected.Length; index++)
                {
                    var group = PdfDocumentSeparations.FindGroup(info, index)!;
                    var plate = group.Separations[PdfDocumentSeparations.IndexOf(group, index)];
                    await Assert.That(plate.Colorant).IsEqualTo(SeparationPdf.FirstColorants[selected[index]]);
                    await Assert.That(plate.SpaceKind).IsEqualTo(PdfSeparationSpaceKind.Separation);
                }
            },
            iter: Samples);

    /// <summary>Page lookup agrees with the generated sheet membership regardless of the order of composite pages.</summary>
    /// <param name="cancellationToken">Cancels page loads.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task MapsPrintedSheetsToPageIndices(CancellationToken cancellationToken) =>
        Gen.Bool.Array[1, MaxPages].SampleAsync(
            async split =>
            {
                var entries = split.Select(static (separated, index) => separated ? $"/Pages [{index + FirstPage} 0 R] /DeviceColorant /Cyan" : null).ToArray();
                using var document = PdfDocumentReader.Open(SeparationPdf.CreatePages(entries), null);
                var info = await PdfDocumentSeparations.GetSeparationsAsync(document, cancellationToken);
                await Assert.That(info.Groups.Length).IsEqualTo(split.Count(static separated => separated));
                await Assert.That(info.Findings).IsEmpty();
                await Assert.That(PdfDocumentSeparations.GetSeparations(document)).IsSameReferenceAs(info);
                var groupIndex = 0;
                for (var i = 0; i < split.Length; i++)
                {
                    var group = PdfDocumentSeparations.FindGroup(info, i);
                    if (!split[i])
                    {
                        await Assert.That(group).IsNull();
                        continue;
                    }

                    var separation = group!.Separations.Single();
                    await Assert.That(group.Index).IsEqualTo(groupIndex);
                    await Assert.That(separation.PageIndex).IsEqualTo(i);
                    await Assert.That(separation.Colorant).IsEqualTo("Cyan");
                    await Assert.That(separation.SpaceColorants).IsEmpty();
                    await Assert.That(PdfDocumentSeparations.IndexOf(group, i)).IsEqualTo(0);
                    groupIndex++;
                }

                if (groupIndex == 0)
                {
                    await Assert.That(info).IsSameReferenceAs(PdfSeparationInfo.Empty);
                }
            },
            iter: Samples);
}
