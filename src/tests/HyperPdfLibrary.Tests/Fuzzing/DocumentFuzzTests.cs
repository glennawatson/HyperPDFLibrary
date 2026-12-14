// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Robustness;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Whole documents under CsCheck: random files and damaged copies of real ones open and read or fail with a <see cref="PdfException"/>,
/// whatever opens saves and reopens to the same objects, and created documents keep their pages and text.
/// </summary>
public sealed class DocumentFuzzTests
{
    /// <summary>The documents a reader opens in one fuzz test; each takes milliseconds, and shrinking reruns them.</summary>
    private const int DocumentIterations = 150;

    /// <summary>The largest generated page side in points.</summary>
    private const int MaximumPageSide = 1440;

    /// <summary>The smallest generated page side in points.</summary>
    private const int MinimumPageSide = 72;

    /// <summary>The most pages in a created document.</summary>
    private const int MaximumPages = 6;

    /// <summary>The most words on a created line.</summary>
    private const int MaximumWords = 6;

    /// <summary>The longest generated word.</summary>
    private const int MaximumWordLength = 10;

    /// <summary>The size of created text.</summary>
    private const float FontSize = 12F;

    /// <summary>The left edge of created text.</summary>
    private const float TextLeft = 10F;

    /// <summary>The distance from the top of the page to the first baseline.</summary>
    private const float TextTop = 30F;

    /// <summary>The largest difference between a created and a reopened page side, in points.</summary>
    private const float SizeTolerance = 0.01F;

    /// <summary>The most generated objects in a token soup document.</summary>
    private const int MaximumSoupObjects = 6;

    /// <summary>The letters and digits words are made of.</summary>
    private const string WordLetters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    /// <summary>Gets the seed documents the damage starts from.</summary>
    private static List<RobustnessSeeds.Seed> Seeds { get; } = RobustnessSeeds.Create();

    /// <summary>Gets damaged copies of every seed document.</summary>
    private static Gen<byte[]> DamagedSeeds { get; } = Gen.OneOf([.. Seeds.Select(static seed => FuzzInputs.Damaged(seed.Bytes))]);

    /// <summary>Gets small documents whose page, content and extra objects are token soup, with a correct cross-reference table.</summary>
    private static Gen<byte[]> SoupDocuments { get; } =
        Gen.Select(FuzzInputs.SyntaxSoup, FuzzInputs.SyntaxSoup.Array[0, MaximumSoupObjects]).Select(static (content, extras) =>
        {
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
                MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(content)),
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            };
            objects.AddRange(extras.Select(Encoding.Latin1.GetString));
            return MiniPdf.Build([.. objects]);
        });

    /// <summary>Gets a line of words made of letters and digits, single spaced.</summary>
    private static Gen<string> Line { get; } =
        Gen.Char[WordLetters].Array[1, MaximumWordLength].Select(static letters => new string(letters)).Array[1, MaximumWords].Select(static words => string.Join(' ', words));

    /// <summary>Random bytes and token soup, with and without a PDF header, open and read or fail with a <see cref="PdfException"/>.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task RandomFilesOpenOrFail() =>
        Gen.Select(FuzzInputs.BytesOrSyntax, Gen.Bool)
            .Select(static (body, header) => header ? [.. "%PDF-1.7\n"u8, .. body] : body)
            .SampleAsync(OpensOrFailsAsync, iter: DocumentIterations);

    /// <summary>Damaged copies of real documents open and read or fail with a <see cref="PdfException"/>.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task DamagedDocumentsOpenOrFail() => DamagedSeeds.SampleAsync(OpensOrFailsAsync, iter: DocumentIterations);

    /// <summary>Documents with token soup objects and content open and read or fail with a <see cref="PdfException"/>.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task SoupDocumentsOpenOrFail() => SoupDocuments.SampleAsync(OpensOrFailsAsync, iter: DocumentIterations);

    /// <summary>Whatever damaged document the reader accepts saves compactly with every page, reopens without repair, and saves again unchanged.</summary>
    [Test]
    public void AcceptedDocumentsSaveAndReopen() =>
        Gen.Frequency((1, DamagedSeeds), (1, SoupDocuments)).Sample(
            static file =>
            {
                PdfObjectStore store;
                try
                {
                    store = StoreOpening.Open(file, RobustnessSeeds.OwnerPassword);
                }
                catch (PdfException)
                {
                    return;
                }

                using (store)
                {
                    // The first save may repair what the damage broke, such as a page with no /Resources, so the property is
                    // that it keeps every page and that saving what it wrote changes nothing more.
                    byte[] saved;
                    try
                    {
                        saved = PdfCompactWriter.Save(store, PdfCompactOptions.Default);
                    }
                    catch (PdfException exception) when (exception.Error == PdfError.Security && exception.Message.Contains("/KDFSalt", StringComparison.Ordinal))
                    {
                        // Damage cut the salt short, so the integrity protection the document asks for cannot be written.
                        return;
                    }

                    using var first = StoreOpening.Open(saved, RobustnessSeeds.OwnerPassword);
                    using var second = StoreOpening.Open(PdfCompactWriter.Save(first, PdfCompactOptions.Default), RobustnessSeeds.OwnerPassword);
                    if (first.WasRepaired || second.WasRepaired)
                    {
                        throw new InvalidOperationException("A saved copy needed repair to reopen.");
                    }

                    var pages = PdfPageSet.Read(store).Count;
                    if (PdfPageSet.Read(first).Count != pages)
                    {
                        throw new InvalidOperationException($"The saved copy has {PdfPageSet.Read(first).Count} pages of {pages}.");
                    }

                    var once = ObjectDescriber.DescribeGraph(first);
                    var twice = ObjectDescriber.DescribeGraph(second);
                    if (once != twice)
                    {
                        throw new InvalidOperationException($"Saving again changed the document.{Environment.NewLine}Once:  {once}{Environment.NewLine}Twice: {twice}");
                    }
                }
            },
            iter: DocumentIterations);

    /// <summary>A created document of any page sizes and text reopens with the same pages, and each line of text extracts.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task CreatedDocumentsKeepPagesAndText() =>
        Gen.Select(Gen.Int[MinimumPageSide, MaximumPageSide], Gen.Int[MinimumPageSide, MaximumPageSide], Line)
            .Array[1, MaximumPages]
            .SampleAsync(
                static async pages =>
                {
                    var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                    var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
                    foreach (var (width, height, line) in pages)
                    {
                        var canvas = creator.BeginPage(width, height);
                        try
                        {
                            canvas.DrawText(font, FontSize, TextLeft, height - TextTop, line);
                            _ = canvas.Finish();
                        }
                        finally
                        {
                            canvas.Dispose();
                        }
                    }

                    using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                    if (document.PageCount != pages.Length)
                    {
                        throw new InvalidOperationException($"{document.PageCount} pages reopened of {pages.Length}.");
                    }

                    for (var i = 0; i < pages.Length; i++)
                    {
                        var page = PdfDocumentPages.GetPage(document, i);
                        var (width, height, line) = pages[i];
                        if (Math.Abs(page.Width - width) > SizeTolerance || Math.Abs(page.Height - height) > SizeTolerance)
                        {
                            throw new InvalidOperationException($"Page {i} reopened at {page.Width} by {page.Height}, not {width} by {height}.");
                        }

                        var text = await PdfDocumentText.GetTextPageAsync(document, i, CancellationToken.None);
                        if (!text.Text.Contains(line, StringComparison.Ordinal))
                        {
                            throw new InvalidOperationException($"Page {i} text '{text.Text}' lost '{line}'.");
                        }
                    }
                },
                iter: DocumentIterations);

    /// <summary>Opens and reads a file on a worker with a deadline, and fails the sample on a crash or hang.</summary>
    /// <param name="file">The file.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The file crashed or hung the reader.</exception>
    private static async Task OpensOrFailsAsync(byte[] file)
    {
        var result = await MutantRunner.RunAsync(file);
        if (result.Problem is { } problem)
        {
            throw new InvalidOperationException(problem);
        }
    }
}
