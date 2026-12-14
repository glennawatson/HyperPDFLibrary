// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Rebuilds compositions from generated reading-order trees spread over pages, and lays them out.</summary>
public sealed class CompositionRebuildFuzzTests
{
    /// <summary>The longest tape the pages are made from.</summary>
    private const int TapeLength = 600;

    /// <summary>The number of documents.</summary>
    private const int Samples = 2000;

    /// <summary>The most pages.</summary>
    private const int MostPages = 4;

    /// <summary>The most blocks on a page.</summary>
    private const int MostBlocks = 3;

    /// <summary>The most rows of a table.</summary>
    private const int MostRows = 4;

    /// <summary>The most columns of a table.</summary>
    private const int MostColumns = 3;

    /// <summary>The page height.</summary>
    private const float PageHeight = 500F;

    /// <summary>Text of cells and paragraphs, some ending a sentence.</summary>
    private static readonly string[] Words = ["Name", "Value", "goes on", "ends.", string.Empty];

    /// <summary>Whatever the tree, the blocks rebuilt from it lay out.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    [Test]
    public void RebuiltBlocksLayOut(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).Sample(
            tape =>
            {
                var choices = new Choices(tape);
                var builder = new CompositionBuilder(new()
                {
                    JoinTablesAcrossPages = !choices.Uncommon(),
                    FigureFallback = choices.Flag() ? static node => node.Children.Count > 0 ? PdfParagraph.Of("figure") : null : null,
                });
                AddPages(choices, builder);
                builder.Finish();
                var creator = CompositionKit.CreateCreator(choices.Flag());
                var composition = CompositionKit.Compose(creator, PageHeight, [.. builder.Blocks]);
                return PdfComposer.Plan(creator, composition, null, cancellationToken).PageCount > 0;
            },
            iter: Samples);

    /// <summary>Adds the blocks of some pages.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="builder">The builder.</param>
    private static void AddPages(Choices choices, CompositionBuilder builder)
    {
        var pages = choices.Between(1, MostPages);
        for (var page = 0; page < pages; page++)
        {
            var blocks = choices.Between(1, MostBlocks);
            for (var i = 0; i < blocks; i++)
            {
                builder.Add(MakeBlock(choices), page, i == 0, i == blocks - 1);
            }
        }
    }

    /// <summary>Makes a table, a paragraph or a tree of any shape.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The block.</returns>
    private static PdfSemanticNode MakeBlock(Choices choices) => choices.Next(MostBlocks) switch
    {
        0 => MakeTable(choices),
        1 => Node(PdfSemanticRole.Paragraph, choices.Pick(Words)),
        _ => SemanticTreeFuzzTests.MakeNode(choices, [], 1),
    };

    /// <summary>Makes a table whose first row is often a header, with cells that often repeat between tables.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The table.</returns>
    private static PdfSemanticNode MakeTable(Choices choices)
    {
        var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
        var columns = choices.Between(1, MostColumns);
        var rows = choices.Next(MostRows);
        for (var r = 0; r < rows; r++)
        {
            var row = new PdfSemanticNode(PdfSemanticRole.TableRow, PdfNodeOrigin.Tagged, 0);
            var header = r == 0 && !choices.Uncommon();
            for (var c = 0; c < columns; c++)
            {
                // Heading cells usually read the same, so that a table carried onto the next page often repeats its heading.
                var word = header && !choices.Uncommon() ? Words[0] : choices.Pick(Words);
                row.Add(Node(header ? PdfSemanticRole.TableHeaderCell : PdfSemanticRole.TableCell, word));
            }

            table.Add(row);
        }

        return table;
    }

    /// <summary>Makes a node with text.</summary>
    /// <param name="role">The role.</param>
    /// <param name="text">The text.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text) => new(role, PdfNodeOrigin.Tagged, 0) { Text = text };
}
