// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/VT claims and the partition of printed pages into records.</summary>
public sealed class PdfVtReaderFuzzTests
{
    /// <summary>The number of generated record sets or files.</summary>
    private const int Samples = 100;

    /// <summary>The largest page count in a generated record set.</summary>
    private const int MaxPages = 24;

    /// <summary>A level below the leaf records.</summary>
    private const int BelowLeaves = 2;

    /// <summary>Findings distinguish missing endpoints, gaps, overlaps and pages outside the job.</summary>
    [Test]
    public void ChecksPartitionAgainstPageCount() =>
        Gen.Int[1, MaxPages].Sample(
            static count =>
            {
                var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
                List<PdfVtRecord> records = [new(0, count - 1, metadata)];
                var findings = new List<string>();
                PdfVtReader.Check(records, count, 0, findings);
                if (findings.Count != 0)
                {
                    return false;
                }

                records = [new(null, null, metadata), new(0, null, metadata), new(1, 0, metadata), new(1, count, metadata), new(count, count, metadata)];
                PdfVtReader.Check(records, count, 0, findings);
                return findings.SequenceEqual([
                    "Record 1 has no valid page range.",
                    "Record 2 has no valid page range.",
                    "Record 3 has no valid page range.",
                    "Pages 1 to 1 belong to no record.",
                    $"Record 5 starts at page {count + 1}, which an earlier record already holds or comes before it.",
                    $"A record ends beyond the last page ({count}).",
                ]);
            },
            iter: Samples);

    /// <summary>The claim is trimmed, and only nodes at the stated level contribute page ranges and metadata.</summary>
    [Test]
    public void ReadsOnlyTheClaimedRecordLevel() =>
        Gen.Select(Gen.OneOf(string.Empty, "pdf/vt-1", "PDF/VT-2", "Pdf/VT-2s", "unknown"), Gen.Int[-1, BelowLeaves], Gen.Bool, Gen.Bool).Sample(
            static (claim, level, hasHierarchy, hasNode) =>
            {
                var catalog = hasHierarchy ? "/DPartRoot 4 0 R" : string.Empty;
                var root = hasNode ? "/DPartRootNode 5 0 R" : string.Empty;
                using var document = PdfDocumentReader.Open(
                    MiniPdf.BuildWithTrailer(
                        claim.Length == 0 ? string.Empty : "/Info 7 0 R",
                        $"<< /Type /Catalog /Pages 2 0 R {catalog} >>",
                        "<< /Type /Pages /Count 2 /Kids [3 0 R 8 0 R] >>",
                        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>",
                        $"<< {root} /NodeNameList [/Job /Record] /RecordLevel {level.ToString(CultureInfo.InvariantCulture)} >>",
                        "<< /DParts [[6 0 R]] /Start 3 0 R /End 8 0 R >>",
                        "<< /Start 3 0 R /DPM << /Recipient (Alice) >> >>",
                        $"<< /GTS_PDFVTVersion ( {claim} ) >>",
                        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>"),
                    null);
                var report = PdfVtReader.Read(document);
                var expected = claim switch
                {
                    "" => PdfVtFlavor.None,
                    "pdf/vt-1" => PdfVtFlavor.Vt1,
                    "PDF/VT-2" => PdfVtFlavor.Vt2,
                    "Pdf/VT-2s" => PdfVtFlavor.Vt2s,
                    _ => PdfVtFlavor.Unknown,
                };
                if (report.Flavor != expected || report.IsClaimed != (claim.Length != 0)
                    || report.Claim != (claim.Length == 0 ? null : claim)
                    || !report.NodeNames.SequenceEqual(hasHierarchy ? ["Job", "Record"] : Array.Empty<string>()))
                {
                    return false;
                }

                if (!hasHierarchy || !hasNode)
                {
                    return report.Records.Length == 0 && report.IsStructureSound == !report.IsClaimed;
                }

                if (level != report.RecordLevel || level is < 0 or > 1)
                {
                    return level == report.RecordLevel && report.Records.Length == 0 && !report.IsStructureSound;
                }

                var record = report.Records.Single();
                return record.StartPage == 0 && record.EndPage == (level == 0 ? 1 : 0)
                    && report.IsStructureSound == (level == 0) && (level == 0 || record.Metadata["Recipient"] == "Alice");
            },
            iter: Samples);
}
