// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the reader groups imperfect plate lists and reports unusable colour spaces.</summary>
public sealed class SeparationReaderFuzzTests
{
    /// <summary>The number of source pages with separation information in the conflicting groups.</summary>
    private const int Plates = 3;

    /// <summary>A plate goes into the first group that mentions it. Duplicates and stray references do not create new plates.</summary>
    [Test]
    public void ConflictsDoNotDuplicateAPlate() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (missingList, shared) =>
        {
            const string first = "[3 0 R 4 0 R 3 0 R 6 0 R 0 91 0 R]";
            var second = missingList ? string.Empty : "/Pages [4 0 R]";
            string?[] entries =
            [
                $"/Pages {(shared ? "7 0 R" : first)} /DeviceColorant (Cyan)",
                $"{(shared ? "/Pages 7 0 R" : second)} /DeviceColorant /Yellow",
                "/Pages [5 0 R 4 0 R] /DeviceColorant /Black",
                null,
            ];
            using var doc = PdfDocumentReader.Open(SeparationPdf.CreatePages(entries, first), null);
            var result = SeparationReader.Read(doc, CancellationToken.None);
            var found = result.Findings.Select(static f => f.Problem).ToHashSet();
            var pages = result.Groups.SelectMany(static g => g.Separations).Select(static p => p.PageIndex);
            return pages.SequenceEqual(Enumerable.Range(0, Plates))
                && found.Contains(PdfSeparationProblem.MemberWithoutSeparationInfo) && found.Contains(PdfSeparationProblem.NotAPage)
                && found.Contains(PdfSeparationProblem.PageInTwoGroups) && found.Contains(PdfSeparationProblem.MissingPages) == (!shared && missingList)
                && found.Contains(PdfSeparationProblem.PagesMismatch) == (!shared && !missingList);
        });

    /// <summary>Only complete Separation and DeviceN arrays with a list of names identify colorants.</summary>
    [Test]
    public void InvalidColorSpacesAreReportedAndIgnored() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (matching, attributes) =>
        {
            var color = matching ? "(Cyan)" : "/Other";
            var device = $"[/DeviceN [/Cyan /Black] /DeviceRGB 0 {(attributes ? "<< >>" : string.Empty)}]";
            string[] spaces =
            [
                device,
                "[/Separation /Cyan /DeviceRGB 0]",
                "[/DeviceN [] /DeviceRGB 0]",
                "[/DeviceN null /DeviceRGB 0]",
                "[/DeviceN [/Cyan 1] /DeviceRGB 0]",
                "[/Separation null /DeviceRGB 0]",
                "[/DeviceN]",
                "/DeviceRGB",
                "[/Separation]",
            ];
            foreach (var space in spaces)
            {
                var valid = space == device || space.StartsWith("[/Separation /Cyan", StringComparison.Ordinal);
                string?[] entries = [$"/DeviceColorant {color} /Pages [3 0 R] /ColorSpace {space}", "/DeviceColorant () /Pages [3 0 R]"];
                using var doc = PdfDocumentReader.Open(SeparationPdf.CreatePages(entries), null);
                var result = SeparationReader.Read(doc, CancellationToken.None);
                var findings = result.Findings.Select(static f => f.Problem).ToHashSet();
                if (findings.Contains(PdfSeparationProblem.InvalidColorSpace) == valid || findings.Contains(PdfSeparationProblem.ColorantMismatch) != (valid && !matching)
                    || !findings.Contains(PdfSeparationProblem.MissingColorant) || !findings.Contains(PdfSeparationProblem.MissingPages))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Entries after the list limit do not affect either the color space or group membership.</summary>
    [Test]
    public void ExcessiveListsStopAtTheBoundary() =>
        Gen.Bool.Sample(static extra =>
        {
            var count = SeparationReader.MaxListEntries + (extra ? 1 : 0);
            var pages = string.Join(' ', Enumerable.Repeat("3 0 R", count));
            var names = string.Join(' ', Enumerable.Repeat("/Cyan", count));
            using var doc = PdfDocumentReader.Open(SeparationPdf.CreatePages([$"/DeviceColorant /Cyan /Pages [{pages}] /ColorSpace [/DeviceN [{names}] /DeviceRGB 0]"]), null);
            var result = SeparationReader.Read(doc, CancellationToken.None);
            var findings = result.Findings.Select(static f => f.Problem).ToHashSet();
            return result.Groups.Single().Separations.Length == 1 && findings.Contains(PdfSeparationProblem.InvalidColorSpace) == extra
                && findings.Contains(PdfSeparationProblem.TooManyEntries) == extra;
        });

    /// <summary>The reader keeps all entries up to its page limit and reports the first extra page.</summary>
    [Test]
    public void PageLimitIsEnforced() =>
        Gen.Byte.Sample(
            static extra =>
            {
                const int limit = SeparationReader.MaxSeparationPages;
                using var doc = PdfDocumentReader.Open(SeparationPdf.CreateMany(limit + 1 + extra), null);
                var result = SeparationReader.Read(doc, CancellationToken.None);
                return result.Groups.Length == limit && result.Findings.Single() == new PdfSeparationFinding(limit, PdfSeparationProblem.TooManyEntries);
            },
            iter: 1);
}
