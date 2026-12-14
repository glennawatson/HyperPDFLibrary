// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Writes generated reading-order trees, of any shape, as HTML, Markdown and JSON.</summary>
public sealed class SemanticTreeFuzzTests
{
    /// <summary>The longest tape a tree is made from.</summary>
    private const int TapeLength = 600;

    /// <summary>The number of trees.</summary>
    private const int Samples = 3000;

    /// <summary>The most levels of nodes below a page.</summary>
    private const int Depth = 4;

    /// <summary>The most children of a node.</summary>
    private const int MostChildren = 5;

    /// <summary>The most headings levels, one past what HTML has.</summary>
    private const int Levels = 8;

    /// <summary>The most rows or columns a cell takes.</summary>
    private const int MostSpan = 3;

    /// <summary>Text of a node, some of it meaningful to a writer.</summary>
    private static readonly string[] Texts = ["word", string.Empty, "a | b", "<tag> & \"quote\"", "# *star* [link](x)", "two\nlines", "1. item"];

    /// <summary>Link addresses.</summary>
    private static readonly string?[] Links = [null, "https://example.test/a b(c)", "#page-2", string.Empty];

    /// <summary>Every role a node may have.</summary>
    private static readonly PdfSemanticRole[] Roles = Enum.GetValues<PdfSemanticRole>();

    /// <summary>Every list numbering.</summary>
    private static readonly PdfListNumbering[] Numberings = Enum.GetValues<PdfListNumbering>();

    /// <summary>Every kind of running matter.</summary>
    private static readonly PdfPaginationKind[] Paginations = Enum.GetValues<PdfPaginationKind>();

    /// <summary>Every alignment.</summary>
    private static readonly PdfTextAlignment[] Alignments = Enum.GetValues<PdfTextAlignment>();

    /// <summary>Roles that make up tables and lists, chosen more often so that they nest.</summary>
    private static readonly PdfSemanticRole[] Structures =
    [
        PdfSemanticRole.Table, PdfSemanticRole.TableRow, PdfSemanticRole.TableHeaderCell, PdfSemanticRole.TableCell, PdfSemanticRole.List,
        PdfSemanticRole.ListItem, PdfSemanticRole.ListLabel, PdfSemanticRole.Caption, PdfSemanticRole.Link, PdfSemanticRole.Inline,
    ];

    /// <summary>A table whose rows have one width and no spans is written as a Markdown table that marks each column's alignment.</summary>
    [Test]
    public void SimpleTablesMarkTheirAlignments() =>
        Gen.Select(Gen.Int[0, Alignments.Length - 1].Array[1, MostChildren], Gen.Int[1, MostSpan]).Sample(
            static (alignments, rows) =>
            {
                var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
                for (var r = 0; r < rows; r++)
                {
                    var row = new PdfSemanticNode(PdfSemanticRole.TableRow, PdfNodeOrigin.Tagged, 0);
                    foreach (var alignment in alignments)
                    {
                        row.Add(new(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0) { Alignment = Alignments[alignment] });
                    }

                    table.Add(row);
                }

                var page = new PdfSemanticPage(0, PdfNodeOrigin.Tagged, [table], null);
                var written = Write(page, new(new(), []), SemanticMarkdownWriter.WritePage);
                var marks = string.Concat(alignments.Select(static a => Alignments[a] switch
                {
                    PdfTextAlignment.Center => " :-: |",
                    PdfTextAlignment.End => " --: |",
                    _ => " --- |",
                }));
                return written.Contains($"|{marks}\n", StringComparison.Ordinal);
            });

    /// <summary>Every writer takes any tree, writes the same thing twice and writes JSON that reads back.</summary>
    [Test]
    public void AnyTreeIsWritten() =>
        Choices.Tape(TapeLength).Sample(
            static tape =>
            {
                var choices = new Choices(tape);
                var options = new PdfSemanticExportOptions { IncludeArtifacts = choices.Flag(), IncludePageAnchors = choices.Flag(), IncludeGeometry = choices.Flag() };
                var furniture = new HashSet<PdfSemanticNode>();
                List<PdfSemanticNode> nodes = [];
                for (var i = choices.Next(MostChildren); i > 0; i--)
                {
                    nodes.Add(MakeNode(choices, furniture, 0));
                }

                var page = new PdfSemanticPage(choices.Next(MostChildren), choices.Flag() ? PdfNodeOrigin.Tagged : PdfNodeOrigin.Inferred, nodes, null)
                {
                    Artifacts = choices.Flag() ? [MakeNode(choices, furniture, Depth)] : [],
                };
                var context = new SemanticContext(options, furniture);
                return Write(page, context, SemanticHtmlWriter.WritePage) == Write(page, context, SemanticHtmlWriter.WritePage)
                    && Write(page, context, SemanticMarkdownWriter.WritePage) == Write(page, context, SemanticMarkdownWriter.WritePage)
                    && IsJson(page, context);
            },
            iter: Samples);

    /// <summary>Makes a node and the nodes below it.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="furniture">Receives the nodes treated as page furniture.</param>
    /// <param name="depth">How deep the node is.</param>
    /// <returns>The node.</returns>
    internal static PdfSemanticNode MakeNode(Choices choices, HashSet<PdfSemanticNode> furniture, int depth)
    {
        var node = MakeLeaf(choices);
        if (choices.Rare())
        {
            _ = furniture.Add(node);
        }

        for (var i = depth < Depth ? choices.Next(MostChildren) : 0; i > 0; i--)
        {
            var child = MakeNode(choices, furniture, depth + 1);
            node.Add(child);
            if (choices.Rare())
            {
                child.AddHeader(node);
            }
        }

        return node;
    }

    /// <summary>Writes a page as text.</summary>
    /// <param name="page">The page.</param>
    /// <param name="context">What to keep.</param>
    /// <param name="writer">The writer.</param>
    /// <returns>The text.</returns>
    private static string Write(PdfSemanticPage page, SemanticContext context, Action<PdfSemanticPage, SemanticContext, StringBuilder> writer)
    {
        var output = new StringBuilder();
        writer(page, context, output);
        return output.ToString();
    }

    /// <summary>Writes a page as JSON and reads it back.</summary>
    /// <param name="page">The page.</param>
    /// <param name="context">What to keep.</param>
    /// <returns>Whether it reads back as an object.</returns>
    private static bool IsJson(PdfSemanticPage page, SemanticContext context)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            SemanticJsonWriter.WritePage(writer, page, context);
        }

        using var parsed = JsonDocument.Parse(stream.ToArray());
        return parsed.RootElement.ValueKind == JsonValueKind.Object;
    }

    /// <summary>Makes a node without children.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode MakeLeaf(Choices choices)
    {
        var role = choices.Flag() ? choices.Pick(Structures) : choices.Pick(Roles);
        return new(role, choices.Flag() ? PdfNodeOrigin.Tagged : PdfNodeOrigin.Inferred, 0)
        {
            Text = choices.Pick(Texts),
            ActualText = choices.Uncommon() ? choices.Pick(Texts) : null,
            InferredAlternateText = choices.Uncommon() ? choices.Pick(Texts) : null,
            InferredLanguage = choices.Uncommon() ? "en" : null,
            LinkUri = choices.Pick(Links),
            FieldLabel = choices.Uncommon() ? choices.Pick(Texts) : null,
            Level = choices.Next(Levels) - 1,
            ListNumbering = choices.Flag() ? choices.Pick(Numberings) : PdfListNumbering.None,
            Pagination = choices.Uncommon() ? choices.Pick(Paginations) : PdfPaginationKind.None,
            Alignment = choices.Pick(Alignments),
            Row = choices.Next(MostChildren) - 1,
            Column = choices.Next(MostChildren) - 1,
            RowSpan = choices.Between(1, MostSpan),
            ColumnSpan = choices.Between(1, MostSpan),
            Scope = choices.Flag() ? PdfTableScope.None : (PdfTableScope)choices.Next((int)PdfTableScope.Both + 1),
            Bounds = new(choices.Next(Levels), choices.Next(Levels), choices.Next(Levels), choices.Next(Levels)),
        };
    }
}
