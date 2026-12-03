// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks the less common Markdown syntax: escapes, breaks, code spans, autolinks, raw HTML, lazy lines, indented code and tables.</summary>
public sealed partial class PdfMarkdownTests
{
    /// <summary>Each piece of syntax gives the blocks and text it stands for.</summary>
    /// <param name="markdown">The Markdown.</param>
    /// <param name="expected">The blocks' text: blocks split by a bar, lines by a slash, links in braces.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("a\\*b \\c end\\", "a*b \\c end\\")]
    [Arguments("one\\\ntwo", "one/two")]
    [Arguments("one  \ntwo", "one/two")]
    [Arguments("a ``code` c", "a ``code` c")]
    [Arguments("*a `*` b* and *c \\* d*", "a * b and c * d")]
    [Arguments("[a `]` b](https://x.example) [c \\] d](https://y.example)", "{a ] b} {c ] d}")]
    [Arguments("<https://example.com> <me@example.com>", "{https://example.com} {me@example.com}")]
    [Arguments("<div>\nraw <b", "<div>/raw <b")]
    [Arguments("<div", "<div")]
    [Arguments("</div>\n\n<!-- c -->\n\n<?x?>", "</div>|<!-- c -->|<?x?>")]
    [Arguments("x <foo> <> <not a link> a < b <javascript:alert(1)>", "x <foo> <> <not a link> a < b javascript:alert(1)")]
    [Arguments("*a `b* c", "a `b c")]
    [Arguments("` a ` `  ` ~a~", "a    ~a~")]
    [Arguments("[x][open [y][] [abc\n\n[y]: https://y.example", "[x][open {y} [abc")]
    [Arguments("[a](https://x.example 'T') [b](<https://z.example>)\n\n[r]: https://r.example", "{a} {b}")]
    [Arguments("- a\n\n      code", "a|code")]
    [Arguments("| a |\n| -x |", "| a | | -x |")]
    [Arguments("<foo> <not a link> a < b <> x", "<foo> <not a link> a < b <> x")]
    [Arguments("a <b", "a <b")]
    [Arguments("[x][missing] [y]( ![z](", "[x][missing] [y]( ![z](")]
    [Arguments("[r]\n\n[r]: <https://r.example> 'T'\n[e]:\n[a]b]: x", "{r}|[e]: [a]b]: x")]
    [Arguments("~~gone~~ ~~ no~~ _a_b", "gone ~~ no~~ _a_b")]
    [Arguments("1) one\n2) two", "one|two")]
    [Arguments("    code line\n\n    more\n\n\ntext", "code line/ /more|text")]
    [Arguments("> quote\nlazy line\n\nafter", "quote lazy line|after")]
    [Arguments("- item\n\n  more\n- next\nlazy", "item|more|next lazy")]
    [Arguments("-\n  later", "later")]
    [Arguments("| a | b |\n| - | :-: |\n| 1 | 2 \\|", "a|b|1|2 |")]
    [Arguments("a | b\n--- | ---\n1", "a|b|1")]
    [Arguments("| a |\n| x |", "| a | | x |")]
    [Arguments("| a |\n| :: |", "| a | | :: |")]
    [Arguments("Title\n===\n\nSub\n---", "Title|Sub")]
    [Arguments("``` a`b\ncode", "``` a`b code")]
    [Arguments("````\nx\n```\n````", "x/```")]
    [Arguments("\tcode", "code")]
    [Arguments("para\n    not code", "para not code")]
    [Arguments("See[^n]\n\n[^n]: note\n\n    more\nnext", "See|next")]
    [Arguments("| a | b |\n|---|---|\n| only |", "a|b|only|")]
    [Arguments("**a *b* c** *d **e** f*", "a b c d e f")]
    [Arguments("see [^x", "see [^x")]
    [Arguments("![a\nb](img.png)", "[a b]")]
    public async Task SyntaxIsMapped(string markdown, string expected) =>
        await Assert.That(Describe(PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks)).IsEqualTo(expected);

    /// <summary>A code block takes the code typeface when one is given.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CodeBlocksTakeTheCodeTypeface()
    {
        var creator = CompositionKit.CreateCreator(false);
        var family = CompositionKit.CreateStyles(creator).Resolve(PdfStyleNames.Normal).Character.Family!;

        var code = (PdfParagraph)PdfMarkdown.Convert("```\nx\n\n```", new() { CodeFamily = family }, CancellationToken.None).Blocks[0];

        await Assert.That(code.Inlines.OfType<PdfRun>().All(r => r.Format?.Family == family)).IsTrue();
    }

    /// <summary>Nesting past the limit is reported once, however often it happens.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DeepNestingIsReportedOnce()
    {
        var result = PdfMarkdown.Convert("> > > a\n> > >\n> > >\n> > > b\n\n> > > c\n>\n> > > >", new() { MaximumNesting = 1 }, CancellationToken.None);

        await Assert.That(result.Diagnostics.Count).IsEqualTo(1);
    }

    /// <summary>Lines nested past the limit become plain paragraphs, one for each run of lines between blank lines.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FlattenedLinesKeepTheirParagraphs()
    {
        var listed = PdfMarkdown.Convert("- a\n  - b\n\n    c", new() { MaximumNesting = 1 }, CancellationToken.None);
        var quoted = PdfMarkdown.Convert("> > a\n> >\n> >\n> > b", new() { MaximumNesting = 1 }, CancellationToken.None);

        await Assert.That(Describe(listed.Blocks)).IsEqualTo("a|b|c");
        await Assert.That(Describe(quoted.Blocks)).IsEqualTo("a|b");
    }

    /// <summary>An image the resolver does not supply shows its alternative text and is reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImagesTheResolverRefusesAreReported()
    {
        var result = PdfMarkdown.Convert("![alt](img.png)", new() { ResolveImage = static _ => null }, CancellationToken.None);

        await Assert.That(Describe(result.Blocks)).IsEqualTo("[alt]");
        await Assert.That(result.Diagnostics.Single().Issue).IsEqualTo(PdfMarkdownIssue.MissingAsset);
    }

    /// <summary>Describes blocks for comparison.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>Their text: blocks split by a bar, lines by a slash, links in braces.</returns>
    private static string Describe(IReadOnlyList<PdfBlock> blocks)
    {
        var parts = new List<string>();
        foreach (var block in blocks)
        {
            AddBlock(block, parts);
        }

        return string.Join("|", parts);
    }

    /// <summary>Adds the text of a block and the blocks in it.</summary>
    /// <param name="block">The block.</param>
    /// <param name="parts">The text of each block so far.</param>
    private static void AddBlock(PdfBlock block, List<string> parts)
    {
        switch (block)
        {
            case PdfParagraph paragraph:
            {
                var text = new StringBuilder();
                AddInlines(paragraph.Inlines, text);
                parts.Add(text.ToString());
                break;
            }

            case PdfList list:
            {
                foreach (var item in list.Items.SelectMany(static i => i.Blocks))
                {
                    AddBlock(item, parts);
                }

                break;
            }

            case PdfGrid grid:
            {
                foreach (var cell in grid.Rows.SelectMany(static r => r.Cells))
                {
                    AddCell(cell, parts);
                }

                break;
            }

            case PdfFrame frame:
            {
                foreach (var inner in frame.Blocks)
                {
                    AddBlock(inner, parts);
                }

                break;
            }
        }
    }

    /// <summary>Adds the text of a table cell, which is empty when the cell has no blocks.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="parts">The text of each block so far.</param>
    private static void AddCell(PdfGridCell cell, List<string> parts)
    {
        var before = parts.Count;
        foreach (var inner in cell.Blocks)
        {
            AddBlock(inner, parts);
        }

        if (parts.Count == before)
        {
            parts.Add(string.Empty);
        }
    }

    /// <summary>Adds the text of inlines.</summary>
    /// <param name="inlines">The inlines.</param>
    /// <param name="text">The text so far.</param>
    private static void AddInlines(IReadOnlyList<PdfInline> inlines, StringBuilder text)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case PdfRun run:
                {
                    _ = text.Append(run.Text);
                    break;
                }

                case PdfLineBreak:
                {
                    _ = text.Append('/');
                    break;
                }

                case PdfHyperlink link:
                {
                    _ = text.Append('{');
                    AddInlines(link.Content, text);
                    _ = text.Append('}');
                    break;
                }
            }
        }
    }
}
