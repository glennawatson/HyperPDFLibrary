// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Comparison;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the word comparison's bounded fallback independently of text layout and rendering.</summary>
public sealed class WordDiffFuzzTests
{
    /// <summary>Two runs with this many words exceed the four million cell comparison limit.</summary>
    private const int LongRun = 2001;

    /// <summary>The small number of long runs tested.</summary>
    private const int SampleCount = 8;

    /// <summary>Compares the generated runs as a whole without swallowing equal text on either side.</summary>
    [Test]
    public void LongRunsKeepTheirSharedEnds() =>
        Gen.Char['A', 'Z'].Sample(
            static letter =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var page = PdfDocumentPages.GetPage(document, 0);
                var before = string.Join(' ', Enumerable.Repeat(letter.ToString(), LongRun));
                var after = string.Join(' ', Enumerable.Repeat(char.ToLowerInvariant(letter).ToString(), LongRun));
                var change = WordDiff.Compare(Words(page, before), Words(page, after)).Single();
                return change.Kind == PdfTextChangeKind.Replaced && change.BeforeText == before && change.AfterText == after;
            },
            iter: SampleCount);

    /// <summary>Creates logical text with common edges and no glyph geometry.</summary>
    /// <param name="page">The page owning the text.</param>
    /// <param name="words">The generated middle.</param>
    /// <returns>The tokenized comparison input.</returns>
    private static PageWords Words(PdfPage page, string words) => new(new(page, [], [], null, new([], [], null), $" first {words} last ", []), 0);
}
