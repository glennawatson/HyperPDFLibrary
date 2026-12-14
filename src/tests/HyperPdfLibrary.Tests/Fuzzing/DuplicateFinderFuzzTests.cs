// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that only identical mergeable objects are aliased, whatever order they appear in.</summary>
public sealed class DuplicateFinderFuzzTests
{
    /// <summary>The number of generated object lists to search.</summary>
    private const int Samples = 300;

    /// <summary>The number of times the pooled finder searches.</summary>
    private const int Searches = 2;

    /// <summary>The most objects added to a document.</summary>
    private const int MostObjects = 24;

    /// <summary>The most identical streams in an encrypted file.</summary>
    private const int MostCopies = 6;

    /// <summary>The object number of the first generated object.</summary>
    private const int FirstNumber = 4;

    /// <summary>An object number beyond the largest alias table a pooled finder keeps.</summary>
    private const int HugeNumber = 1_100_000;

    /// <summary>The object bodies documents are built from. <c>@</c> stands for a reference to another generated object.</summary>
    private static readonly string[] Bodies =
    [
        "<< /Length 3 >>\nstream\nabc\nendstream",
        "<< /Length 3 >>\nstream\nxyz\nendstream",
        "<< /Length 5 >>\nstream\nabcde\nendstream",
        "<< /Ref @ /Length 3 >>\nstream\nabc\nendstream",
        "<< /StructParent 0 /Length 3 >>\nstream\nabc\nendstream",
        "<< /StructParents 0 /Length 3 >>\nstream\nabc\nendstream",
        "<< /Type /XRef /Length 3 >>\nstream\nabc\nendstream",
        "<< /Type /ObjStm /Length 3 >>\nstream\nabc\nendstream",
        "<< /Type /Font /Subtype /Type1 >>",
        "<< /Type /Font /Next @ >>",
        "<< /Type /FontDescriptor /Flags 4 >>",
        "<< /Type /Encoding >>",
        "<< /Type /ExtGState /CA 1 >>",
        "<< /Type /Annot >>",
        "[]",
        "[/ICCBased @]",
        "[/Indexed /DeviceRGB 0 (abc)]",
        "[/Separation /Ink /DeviceGray @]",
        "[/DeviceN [/Ink] /DeviceGray @]",
        "[/CalRGB << >>]",
        "[/CalGray << >>]",
        "[/Lab << >>]",
        "[/Other 1]",
        "[1 2 3]",
        "[1 (two) 3]",
        "42",
        "null",
    ];

    /// <summary>Every alias points at an object that is not itself an alias, and searching twice agrees.</summary>
    [Test]
    public void AliasesPointAtSurvivingObjects()
    {
        var objects = Gen.Select(Gen.OneOf(Bodies), Gen.Int[0, MostObjects]).Array[1, MostObjects];
        objects.Sample(
            static chosen =>
            {
                using var document = PdfDocumentReader.Open(Build(chosen), null);
                var resources = new OptimizerResources();
                var graph = OptimizerGraph.Collect(document.Objects, false, null, resources);
                var finder = DuplicateFinder.Find(document.Objects, graph, new(), CancellationToken.None);
                var aliases = finder.Aliases;
                var sound = Array.TrueForAll(aliases, target => target == 0 || aliases[target] == 0);
                finder.Return();
                finder.Return();
                graph.Return();
                return sound;
            },
            iter: Samples);
    }

    /// <summary>References that become equal only after their targets merge are merged too.</summary>
    [Test]
    public void ObjectsThatReferToDuplicatesMergeAsWell() =>
        Gen.Int[1, MostObjects].Sample(
            static seed =>
            {
                var inner = string.Create(CultureInfo.InvariantCulture, $"<< /Type /Font /Seed {seed} >>");
                var file = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R /Extra [4 0 R 5 0 R 6 0 R 7 0 R 8 0 R] >>",
                    "<< /Type /Pages /Count 0 /Kids [] >>",
                    "null",
                    "<< /Type /Font /Next 7 0 R >>",
                    "<< /Type /Font /Next 8 0 R >>",
                    "<< /Type /Font /Next 8 0 R >>",
                    inner,
                    inner);
                using var document = PdfDocumentReader.Open(file, null);
                var graph = OptimizerGraph.Collect(document.Objects, false, null, new());
                var finder = DuplicateFinder.Find(document.Objects, graph, new(), CancellationToken.None);
                var aliases = finder.Aliases;
                var merged = aliases[FirstNumber] == 0 && aliases[FirstNumber + 1] == FirstNumber && aliases[FirstNumber + 1 + 1] == FirstNumber;
                finder.Return();
                graph.Return();
                return merged;
            },
            iter: MostObjects);

    /// <summary>Identical streams of an encrypted file merge, and a pooled finder can search again.</summary>
    [Test]
    public void EncryptedStreamsAreComparedByTheirPlainData() =>
        Gen.Select(Gen.OneOf(Bodies[0], Bodies[1], Bodies[1 + 1]), Gen.Int[1 + 1, MostCopies], Gen.OneOf(Gen.Const(PdfEncryptionAlgorithm.Aes128), Gen.Const(PdfEncryptionAlgorithm.Aes256))).Sample(
            static (body, copies, algorithm) =>
            {
                var plain = Build([.. Enumerable.Repeat(body, copies).Select(static copy => (copy, 0))]);
                var password = TestPasswords.Create();
                var file = EncryptionTestFiles.Encrypt(plain, new() { Algorithm = algorithm, UserPassword = password, OwnerPassword = TestPasswords.Create() }, false);
                using var document = PdfDocumentReader.Open(file, password);
                var resources = new OptimizerResources();
                var merged = true;
                for (var search = 0; search < Searches; search++)
                {
                    var graph = OptimizerGraph.Collect(document.Objects, true, null, resources);
                    var finder = DuplicateFinder.Find(document.Objects, graph, new(), CancellationToken.None);
                    merged &= finder.Aliases.Count(static original => original > 0) >= copies - 1;
                    finder.Return();
                    graph.Return();
                }

                return merged;
            },
            iter: MostCopies);

    /// <summary>A cancelled search gives its finder back and reports the cancellation.</summary>
    [Test]
    public void ACancelledSearchStops() =>
        Gen.Select(Gen.OneOf(Bodies), Gen.Int[0, MostObjects]).Array[1, MostObjects].Sample(
            static chosen =>
            {
                // Cancellation is checked between objects that can merge, so the document always holds two such streams.
                using var document = PdfDocumentReader.Open(Build([new(Bodies[0], 0), new(Bodies[0], 0), .. chosen]), null);
                var graph = OptimizerGraph.Collect(document.Objects, false, null, new());
                try
                {
                    _ = DuplicateFinder.Find(document.Objects, graph, new(), new(true));
                    return false;
                }
                catch (OperationCanceledException)
                {
                    return true;
                }
                finally
                {
                    graph.Return();
                }
            },
            iter: MostObjects);

    /// <summary>A very large alias table is dropped rather than kept for the next document.</summary>
    [Test]
    public void AVeryLargeTableIsNotKept() =>
        Gen.Int[0, MostObjects].Sample(
            static extra =>
            {
                var number = HugeNumber + extra;
                const string head = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n";
                const string pages = "2 0 obj\n<< /Type /Pages /Count 0 /Kids [] >>\nendobj\n";
                var last = string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\nnull\nendobj\n");
                var body = head + pages + last;
                var first = head.IndexOf("1 0 obj", StringComparison.Ordinal);
                var xref = string.Create(
                    CultureInfo.InvariantCulture,
                    $"xref\n0 3\n0000000000 65535 f \n{first:D10} 00000 n \n{head.Length:D10} 00000 n \n{number} 1\n{head.Length + pages.Length:D10} 00000 n \n");
                var trailer = string.Create(CultureInfo.InvariantCulture, $"trailer\n<< /Size {number + 1} /Root 1 0 R >>\nstartxref\n{body.Length}\n%%EOF\n");
                using var document = PdfDocumentReader.Open(Encoding.Latin1.GetBytes(body + xref + trailer), null);
                var graph = OptimizerGraph.Collect(document.Objects, false, null, new());
                var finder = DuplicateFinder.Find(document.Objects, graph, new(), CancellationToken.None);
                var large = finder.Aliases.Length;
                finder.Return();
                return large > number && finder.Aliases.Length == 0;
            },
            iter: 1 + 1);

    /// <summary>Builds a document whose catalog reaches every generated object.</summary>
    /// <param name="chosen">The bodies, and which object each reference in them points at.</param>
    /// <returns>The file.</returns>
    private static byte[] Build((string Body, int Target)[] chosen)
    {
        var all = string.Join(' ', Enumerable.Range(FirstNumber, chosen.Length).Select(static n => $"{n} 0 R"));
        var objects = chosen.Select(pair => pair.Body.Replace("@", $"{FirstNumber + (pair.Target % chosen.Length)} 0 R", StringComparison.Ordinal));
        string[] head = [$"<< /Type /Catalog /Pages 2 0 R /Extra [{all}] >>", "<< /Type /Pages /Count 0 /Kids [] >>", "null"];
        return MiniPdf.Build([.. head, .. objects]);
    }
}
