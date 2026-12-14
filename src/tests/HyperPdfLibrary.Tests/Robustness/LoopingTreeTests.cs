// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Robustness;

/// <summary>
/// Runs every operation that walks a tree over files whose trees loop back on themselves twice at each level, so a walk limited
/// only by depth never ends.
/// </summary>
public sealed class LoopingTreeTests
{
    /// <summary>The longest one operation may take on a file of a few objects.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Gets the operations that walk forms, structure, layers and outlines.</summary>
    /// <returns>Each operation's name.</returns>
    public static IEnumerable<string> Operations() => Actions().Keys;

    /// <summary>Every operation ends on a file whose trees loop.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    [Test]
    [MethodDataSource(nameof(Operations))]
    public async Task OperationsEndOnLoopingTrees(string operation) => await Assert.That(await RunWithinLimit(operation, Build("/T (a)", "/T (b)"))).IsTrue();

    /// <summary>Every operation ends when the looping fields have no names, so no count of names can stop a walk.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    [Test]
    [MethodDataSource(nameof(Operations))]
    public async Task OperationsEndOnUnnamedLoopingFields(string operation) => await Assert.That(await RunWithinLimit(operation, Build(string.Empty, string.Empty))).IsTrue();

    /// <summary>Lists the operations.</summary>
    /// <returns>The operations by name.</returns>
    private static Dictionary<string, Action<PdfDocument>> Actions() => new(StringComparer.Ordinal)
    {
        ["read"] = static document => _ = DocumentExerciser.Read(document),
        ["fields"] = static document => _ = PdfFormFieldEditing.GetFields(document),
        ["fdf"] = static document => _ = PdfInterchange.ExportFdf(document),
        ["rename"] = static document => _ = PdfFormFieldRenaming.RenameField(document, "a", "b"),
        ["remove-field"] = static document => _ = PdfFormFieldRemoval.RemoveField(document, "a"),
        ["remove-signatures"] = static document => _ = PdfDocumentSignatureEditing.RemoveSignatures(document),
        ["flatten"] = static document => _ = PdfDocumentFlattening.FlattenAll(document, new(), CancellationToken.None),
        ["extract"] = static document => _ = PdfDocumentPageOperations.ExtractPages(document, [0]),
        ["optimize"] = static document => _ = PdfOptimizer.Optimize(document, new MemoryStream(), new()),
        ["pdfa"] = static document => _ = PdfAValidator.Validate(document, PdfALevel.PdfA2B),
        ["sanitize"] = static document => _ = PdfDocumentSanitizer.Sanitize(document, PdfSanitizeOptions.All),
        ["sign"] = static document => _ = PdfDocumentSigning.Preview(document, PdfSigningOptions.Default, null),
        ["text"] = static document => _ = PdfDocumentText.GetTextPage(document, 0),
        ["content"] = static document => _ = PdfDocumentPageContent.GetPageContent(document, 0),
        ["accessibility"] = static document => _ = PdfDocumentAccessibility.GetAccessibilityReport(document),
        ["tree-json"] = static document => PdfObjectTreeJson.Write(document, new MemoryStream(), new(), CancellationToken.None),
        ["linearize"] = static document => _ = PdfLinearizedWriter.Save(document),
        ["to-pdfa"] = static document => _ = PdfAConverter.SaveAsPdfA(document, PdfALevel.PdfA2B, new MemoryStream()),
        ["to-pdf20"] = static document => _ = Pdf20Converter.SaveAsPdf20(document, new MemoryStream()),
        ["colorants"] = static document => _ = PdfDocumentColorants.GetPageColorants(document, 0),
        ["raster"] = static document => _ = PdfDocumentRaster.GetRasterReport(document, CancellationToken.None),
        ["postscript"] = static document =>
        {
            using var renderer = new PdfPageRenderer(document);
            _ = renderer.WritePostScript([0], PdfRenderFlags.None, PdfPostScriptOptions.Document, new MemoryStream(), CancellationToken.None);
        },
    };

    /// <summary>Runs one operation on its own thread, giving up after the limit.</summary>
    /// <param name="operation">The operation's name.</param>
    /// <param name="file">The file.</param>
    /// <returns><see langword="true"/> when it ended.</returns>
    private static Task<bool> RunWithinLimit(string operation, byte[] file) =>
        Task.Factory.StartNew(
            static state => Run((Job)state!),
            new Job(Actions()[operation], file),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).WaitAsync(Limit);

    /// <summary>Runs one operation on a looping file. A refusal is as good as a result.</summary>
    /// <param name="job">The operation and the file.</param>
    /// <returns><see langword="true"/> when it ended.</returns>
    private static bool Run(Job job)
    {
        using var document = PdfDocumentReader.Open(job.File, null);
        try
        {
            job.Action(document);
        }
        catch (PdfException)
        {
            // The file is refused.
        }
        catch (InvalidOperationException)
        {
            // The change is refused.
        }
        catch (ArgumentException)
        {
            // The name is not there.
        }

        return true;
    }

    /// <summary>
    /// Builds a file whose field, structure, outline, layer, name, number and action trees and forms each hold two entries that
    /// hold both again.
    /// </summary>
    /// <param name="first">The first field's name entry.</param>
    /// <param name="second">The second field's name entry.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(string first, string second) =>
        MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 5 0 R] >> /StructTreeRoot 6 0 R /Outlines 9 0 R /OCProperties 15 0 R "
            + "/Names << /Dests 16 0 R /EmbeddedFiles 16 0 R /JavaScript 16 0 R >> /PageLabels 18 0 R /OpenAction 19 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [14 0 R] /Contents 22 0 R "
            + "/Resources << /XObject << /F 21 0 R >> /Pattern << /P 23 0 R >> /Font << /T 24 0 R >> >> >>",
            $"<< {first} /FT /Sig /Kids [4 0 R 5 0 R 14 0 R] >>",
            $"<< {second} /Kids [4 0 R 5 0 R] >>",
            "<< /Type /StructTreeRoot /K [7 0 R 8 0 R] /ParentTree 18 0 R >>",
            "<< /Type /StructElem /S /Sect /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /P /K [7 0 R 8 0 R] >>",
            "<< /Type /Outlines /First 10 0 R /Last 11 0 R >>",
            "<< /Title (one) /First 10 0 R /Last 11 0 R /Next 11 0 R >>",
            "<< /Title (two) /First 10 0 R /Last 11 0 R /Next 10 0 R >>",
            "<< /Type /OCG /Name (layer) >>",
            "[13 0 R 13 0 R 12 0 R]",
            "<< /Type /Annot /Subtype /Widget /Rect [0 0 9 9] /Parent 4 0 R /P 3 0 R >>",
            "<< /OCGs [12 0 R] /D << /Order 13 0 R >> >>",
            "<< /Kids [16 0 R 17 0 R] >>",
            "<< /Kids [16 0 R 17 0 R] >>",
            "<< /Kids [18 0 R 18 0 R] >>",
            "<< /S /JavaScript /JS (a) /Next [19 0 R 20 0 R] >>",
            "<< /S /JavaScript /JS (b) /Next [19 0 R 20 0 R] >>",
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 9 9] /Resources << /XObject << /F 21 0 R >> >>", "/F Do /F Do"),
            MiniPdf.Stream(string.Empty, "/F Do /F Do /Pattern cs /P scn 0 0 9 9 re f /P scn 0 0 9 9 re f BT /T 9 Tf (aa) Tj ET"),
            MiniPdf.Stream(
                "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 9 9] /XStep 9 /YStep 9 /Resources << /Pattern << /P 23 0 R >> >>",
                "/Pattern cs /P scn 0 0 9 9 re f /P scn 0 0 9 9 re f"),
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 9 9] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs << /a 25 0 R >> "
            + "/Encoding << /Differences [97 /a] >> /FirstChar 97 /LastChar 97 /Widths [9] /Resources << /Font << /T 24 0 R >> >> >>",
            MiniPdf.Stream(string.Empty, "9 0 d0 BT /T 9 Tf (aa) Tj ET"));

    /// <summary>One operation on one file.</summary>
    /// <param name="Action">The operation.</param>
    /// <param name="File">The file.</param>
    private sealed record Job(Action<PdfDocument> Action, byte[] File);
}
