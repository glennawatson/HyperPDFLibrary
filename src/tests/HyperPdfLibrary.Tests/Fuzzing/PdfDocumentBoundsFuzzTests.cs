// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the limits of the page tree walk, the search for a lost page tree root and the readers of damaged catalogs.</summary>
public sealed class PdfDocumentBoundsFuzzTests
{
    /// <summary>The catalog of a file whose page tree root is object 2.</summary>
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>A page whose parent is object 2.</summary>
    private const string Leaf = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>";

    /// <summary>The number of the first object after the catalog and the root.</summary>
    private const int FirstChild = 3;

    /// <summary>The largest number of levels past the limit tried.</summary>
    private const int ExtraLevels = 8;

    /// <summary>An object number far beyond a small file.</summary>
    private const int Distant = 1000;

    /// <summary>A page tree deeper than the limit is cut off, and one that loops back has its repeat ignored.</summary>
    [Test]
    public void DeepAndLoopingTreesAreReported() =>
        Gen.Int[1, ExtraLevels].Sample(static extra =>
        {
            // Each level but the last is a node, so this many nodes puts the deepest past the limit.
            var levels = PdfLimits.MaxPageTreeDepth + 1 + extra;
            var deep = new string[levels + 1];
            deep[0] = Catalog;
            for (var i = 1; i < levels; i++)
            {
                deep[i] = string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{i + FirstChild - 1} 0 R] /Count 1 >>");
            }

            deep[levels] = Leaf;
            string[] looping = [Catalog, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>", Leaf, "<< /Type /Pages /Parent 2 0 R /Kids [2 0 R] /Count 1 >>"];
            return Reported(MiniPdf.Build(deep)) && Reported(MiniPdf.Build(looping));
        });

    /// <summary>The walk's record of visited nodes refuses a repeat, and lets through a number it has no room for.</summary>
    [Test]
    public void TheVisitedRecordRefusesRepeats() =>
        Gen.Int[0, FirstChild].Sample(static number =>
        {
            var walk = new PageTreeWalk(1);
            try
            {
                var first = walk.TryMarkVisited(number);
                var again = walk.TryMarkVisited(number);
                var far = walk.TryMarkVisited(number + Distant) && walk.TryMarkVisited(number + Distant);
                var popped = walk.TryPop(out _);
                return first && !again && far && !popped;
            }
            finally
            {
                walk.Release();
                walk.Release();
            }
        });

    /// <summary>Permissions, application data and associated files are read from whatever parts of the catalog are present.</summary>
    [Test]
    public void SparseCatalogsAreRead() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (perms, legal, dated) =>
        {
            var entries = new StringBuilder("<< /Type /Catalog /Pages 2 0 R ");
            _ = entries.Append(perms ? "/Perms << /UR3 << >> >> " : string.Empty);
            _ = entries.Append(legal ? "/Legal << /Attestation (checked) >> " : string.Empty);
            _ = entries.Append(dated ? "/PieceInfo << /App << /LastModified (D:20260101000000Z) >> >> >>" : "/PieceInfo << /App << >> /Odd 5 >> >>");
            var bytes = MiniPdf.Build(entries.ToString(), "<< /Type /Pages /Count 1 /Kids [3 0 R] >>", Leaf);
            using var document = PdfDocumentReader.Open(bytes, null);
            var permissions = PdfDocumentCatalog.GetPermissions(document);
            var pieces = PdfDocumentCatalog.GetPieceInfo(document);
            var files = PdfDocumentAssociatedFiles.GetAllAssociatedFiles(document);

            // Closing a document twice is allowed.
            Close(document);
            return (permissions is not null) == (perms || legal) && pieces.Length == 1 && (pieces[0].LastModified is not null) == dated && files.Count == 0;
        });

    /// <summary>A file that is not a PDF is reported as unreadable, from bytes or from a path.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task UnreadableFilesAreReported(CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, Distant].SampleAsync(
            async noise =>
            {
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                await File.WriteAllBytesAsync(path, noise, cancellationToken);
                try
                {
                    var fromBytes = CheckBytes(noise);
                    var fromPath = await PdfDocumentCheck.CheckAsync(path, PdfCheckOptions.Default, cancellationToken);
                    return fromBytes.Faults.Count > 0 && fromPath.Faults.Count == fromBytes.Faults.Count;
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: 10);

    /// <summary>Closes a document ahead of its owner.</summary>
    /// <param name="document">The document.</param>
    private static void Close(PdfDocument document) => document.Dispose();

    /// <summary>Checks bytes with the blocking check.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The report.</returns>
    private static PdfCheckReport CheckBytes(byte[] bytes) => PdfDocumentCheck.Check(bytes, PdfCheckOptions.Default);

    /// <summary>Opens a file, reads its pages and looks for a report of a cut off page tree.</summary>
    /// <param name="bytes">The file.</param>
    /// <returns><see langword="true"/> when the limit was reported.</returns>
    private static bool Reported(byte[] bytes)
    {
        var reports = new List<PdfDiagnosticCode>();
        using var document = PdfDocumentReader.OpenWith(bytes, new PdfOpenOptions { Diagnostics = diagnostic => reports.Add(diagnostic.Code) });
        _ = PdfDocumentPages.GetPageSet(document);
        return reports.Contains(PdfDiagnosticCode.RecursionLimit);
    }
}
