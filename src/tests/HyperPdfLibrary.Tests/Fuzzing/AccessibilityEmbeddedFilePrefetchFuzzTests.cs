// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the asynchronous file-specification walk against the catalog and page entries that require filenames.</summary>
public sealed class AccessibilityEmbeddedFilePrefetchFuzzTests
{
    /// <summary>The number of stream-cache pages between the definitions.</summary>
    private const int PaddingPages = 4;

    /// <summary>The number of generated name trees and annotation arrays.</summary>
    private const int Samples = 64;

    /// <summary>Unrelated stream data that keeps the opening read from caching every object.</summary>
    private static readonly string Padding = MiniPdf.Stream(string.Empty, new('x', StreamPdfByteSource.PageSize * PaddingPages));

    /// <summary>Depth and node count independently limit the walk, while missing roots consume no visits.</summary>
    /// <returns>The generated tree walks.</returns>
    [Test]
    public Task BothBudgetsLimitPrefetch() =>
        Gen.Select(Gen.OneOf(Gen.Const((byte)0), Gen.Byte), Gen.OneOf(Gen.Const((byte)0), Gen.Byte)).SampleAsync(static async (length, visits) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var store = document.Objects;
            using var budget = FuzzInputs.Budget();
            var root = PdfValue.Null;
            for (var depth = 0; depth < length; depth++)
            {
                var node = new PdfDictionary(store);
                node.Set(KnownName.Kids, PdfValue.FromArray(new(store, [root])));
                root = PdfValue.FromDictionary(node);
            }

            var remaining = await AccessibilityEmbeddedFilePrefetch.LoadTreeAsync(store, root, visits, budget.Token);
            await Assert.That(remaining).IsEqualTo(visits - Math.Min(visits, Math.Min((int)length, PdfLimits.MaxPageTreeDepth + 1)));
        });

    /// <summary>Each listed attachment needs both filename strings under PDF/UA-1, independent of its visibility or storage location.</summary>
    /// <returns>The report comparisons.</returns>
    [Test]
    public Task OnlyClaimedAttachmentsNeedBothNames() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(1, PdfUaClaim.Part2)),
            Gen.Const(shape.Flag()))).SampleAsync(
            static async (named, annotated, legacyName, unicodeName, part, leaf) =>
            {
                var names = named ? "/Names << /EmbeddedFiles 6 0 R >>" : string.Empty;
                var annotations = annotated ? "/Annots [null 9 0 R << /Subtype /Text >>]" : string.Empty;
                var file = legacyName ? "/F (note)" : "/F /invalid";
                var unicode = unicodeName ? "/UF (note)" : string.Empty;
                var bytes = MiniPdf.Build(
                    $"<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R {names} >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 50 50] {annotations} >>",
                    MiniPdf.Stream("/Type /Metadata /Subtype /XML", AccessibilityPdfs.Packet(part, true)),
                    Padding,
                    leaf ? "<< /Names [(leaf) 8 0 R] >>" : "<< /Kids [null 7 0 R 6 0 R] >>",
                    "<< /Names [(invalid) null (note) 8 0 R (unpaired)] >>",
                    $"<< /Type /Filespec {file} {unicode} >>",
                    "<< /Type /Annot /Subtype /FileAttachment /FS 8 0 R /F 2 >>",
                    Padding);
                using var budget = FuzzInputs.Budget();
                await using var input = new ThrottledStream(bytes, TimeSpan.Zero);
                using var document = await PdfDocumentReader.OpenWithAsync(input, new PdfOpenOptions { CacheBytes = StreamPdfByteSource.PageSize }, budget.Token);
                var report = await PdfDocumentAccessibility.GetAccessibilityReportAsync(document, budget.Token);
                var expected = part == PdfUaClaim.Part1 && !(legacyName && unicodeName) ? (named ? 1 : 0) + (annotated ? 1 : 0) : 0;
                await Assert.That(report.GetCount(PdfAccessibilityCode.EmbeddedFileFilenameInvalid)).IsEqualTo(expected);
            },
            iter: Samples);
}
