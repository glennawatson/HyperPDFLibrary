// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Lays out generated code blocks over small pages.</summary>
public sealed class CodeBlockFlowFuzzTests
{
    /// <summary>The number of generated blocks.</summary>
    private const int Samples = 500;

    /// <summary>The narrowest page.</summary>
    private const int NarrowPage = 60;

    /// <summary>The widest page.</summary>
    private const int WidePage = 300;

    /// <summary>The page margin.</summary>
    private const int Margin = 8;

    /// <summary>The most pieces of code.</summary>
    private const int MostPieces = 30;

    /// <summary>The smallest font size.</summary>
    private const int SmallestSize = 4;

    /// <summary>The largest font size, taller than a small page's text area.</summary>
    private const int LargestSize = 60;

    /// <summary>The largest padding, indent or tab width.</summary>
    private const int LargestSmall = 8;

    /// <summary>The pieces code is made of.</summary>
    private static readonly string[] Pieces = ["value", " ", "    ", "\t", "\n", "\r\n", "\r", "=", "averyveryverylongidentifierwithoutanybreaks", "W", "a b c d e f g h"];

    /// <summary>Every block is written over as many pages as it needs, or refused because it leaves no room for text.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    [Test]
    public void GeneratedBlocksArePaginated(CancellationToken cancellationToken)
    {
        var code = Gen.Int[0, Pieces.Length - 1].Array[0, MostPieces].Select(static picked => string.Concat(picked.Select(static index => Pieces[index])));
        var small = Gen.Int[0, LargestSmall];
        var block = Gen.Select(
            code,
            Gen.Enum<PdfCodeOverflow>(),
            Gen.Int[SmallestSize, LargestSize],
            Gen.Select(small, small, small),
            Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool),
            static (text, overflow, size, measures, looks) => new PdfFlowCodeBlock(text)
            {
                Overflow = overflow,
                FontSize = size,
                Padding = measures.Item1,
                Indent = measures.Item2,
                TabSpaces = measures.Item3,
                BackgroundColor = looks.Item1 ? PdfRgbColor.White : null,
                Border = looks.Item2 ? PdfStroke.Black(1) : null,
                KeepWithNext = looks.Item3,
            });
        var page = Gen.Select(Gen.Int[NarrowPage, WidePage], Gen.Int[NarrowPage, WidePage], Gen.Bool, static (width, height, tagged) => new PageShape(width, height, tagged));
        Gen.Select(block, block, page).Sample((first, second, shape) => Lays(first, second, shape, cancellationToken), iter: Samples);
    }

    /// <summary>Lays out two blocks after a line of text.</summary>
    /// <param name="first">The first block.</param>
    /// <param name="second">The second block.</param>
    /// <param name="shape">The page.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns><see langword="true"/> when the result is acceptable.</returns>
    private static bool Lays(PdfFlowCodeBlock first, PdfFlowCodeBlock second, PageShape shape, CancellationToken cancellationToken)
    {
        var creator = new PdfDocumentCreator(shape.Tagged ? new() { Title = "Code", Language = "en", Tagged = true } : PdfDocumentCreatorOptions.Default);
        var font = creator.EmbedFont(CreationTestKit.OpenFont());
        var options = new PdfFlowOptions(font) { PageWidth = shape.Width, PageHeight = shape.Height, Margin = Margin };
        try
        {
            var pages = PdfTextFlow.Add(creator, [new PdfFlowParagraph("Code"), first, second, new PdfFlowParagraph("End")], options, cancellationToken);
            using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);
            return reopened.PageCount == pages;
        }
        catch (ArgumentOutOfRangeException)
        {
            return shape.Width - (Margin + Margin) <= Math.Max(first.Indent + first.Padding + first.Padding, second.Indent + second.Padding + second.Padding);
        }
    }

    /// <summary>The page a block is laid on.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Tagged">Whether the document is tagged.</param>
    private sealed record PageShape(int Width, int Height, bool Tagged);
}
