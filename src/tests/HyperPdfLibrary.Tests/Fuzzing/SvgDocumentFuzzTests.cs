// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads generated vector pictures, complete and damaged, and draws the ones that are read.</summary>
public sealed class SvgDocumentFuzzTests
{
    /// <summary>The longest tape a picture is built from.</summary>
    private const int TapeLength = 600;

    /// <summary>The number of pictures.</summary>
    private const int Samples = 3000;

    /// <summary>The page height.</summary>
    private const float PageHeight = 400F;

    /// <summary>The deepest nesting a picture may ask for, mostly the default.</summary>
    private static readonly int[] Depths = [64, 64, 64, 1, 3];

    /// <summary>The most elements a picture may ask for, mostly the default.</summary>
    private static readonly int[] Elements = [100_000, 100_000, 100_000, 3, 12];

    /// <summary>The most path commands a picture may ask for, mostly the default.</summary>
    private static readonly int[] PathCommands = [1_000_000, 1_000_000, 1_000_000, 0, 4];

    /// <summary>The longest text a picture may be, mostly the default.</summary>
    private static readonly int[] Lengths = [8_388_608, 8_388_608, 8_388_608, 200];

    /// <summary>Text put into a picture to damage it.</summary>
    private static readonly string[] Damage = [string.Empty, "<", "</g>", "&", "\"", "<!DOCTYPE svg>", "<?xml?>", "\u0001", "&x;", "]]>"];

    /// <summary>A picture is read the same way every time and can be drawn, or is refused as badly formed.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    [Test]
    public void APictureIsDrawnOrRefused(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).Sample(
            tape =>
            {
                var choices = new Choices(tape);
                var options = new PdfSvgOptions
                {
                    MaximumDepth = choices.Pick(Depths),
                    MaximumElements = choices.Pick(Elements),
                    MaximumPathCommands = choices.Pick(PathCommands),
                    MaximumLength = choices.Pick(Lengths),
                };
                var tagged = choices.Flag();
                var source = DamageSometimes(choices, RandomSvg.Create(choices));
                if (Read(source, options) is not { } first)
                {
                    return Read(source, options) is null;
                }

                var second = PdfSvgImage.Parse(source, options);
                return first.Warnings.SequenceEqual(second.Warnings)
                    && BitConverter.SingleToInt32Bits(first.Width) == BitConverter.SingleToInt32Bits(second.Width)
                    && BitConverter.SingleToInt32Bits(first.Height) == BitConverter.SingleToInt32Bits(second.Height)
                    && Draws(first, tagged, cancellationToken);
            },
            iter: Samples);

    /// <summary>Damages a picture now and then by cutting it short or putting text in the middle.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="source">The picture.</param>
    /// <returns>The picture, perhaps damaged.</returns>
    private static string DamageSometimes(Choices choices, string source)
    {
        if (!choices.Rare())
        {
            return source;
        }

        if (choices.Rare())
        {
            return "<g/>";
        }

        var at = choices.Next(source.Length);
        return choices.Flag() ? source[..at] : source.Insert(at, choices.Pick(Damage));
    }

    /// <summary>Reads a picture.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The picture, or <see langword="null"/> when it is refused.</returns>
    private static PdfSvgImage? Read(string source, PdfSvgOptions options)
    {
        try
        {
            return PdfSvgImage.Parse(source, options);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Draws a picture into a document and opens it again.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="tagged">Whether the document is tagged.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns><see langword="true"/> when every page is there and the picture did not fail.</returns>
    private static bool Draws(PdfSvgImage image, bool tagged, CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        var composition = CompositionKit.Compose(creator, PageHeight, image.ToBlock());
        var report = PdfComposer.Compose(creator, composition, null, cancellationToken);
        using var read = PdfDocumentReader.Open(creator.ToArray(), null);
        return read.PageCount == report.PageCount && !report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.ComponentFailed);
    }
}
