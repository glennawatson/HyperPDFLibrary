// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Writes Markdown from a tape of choices: every block and inline construct the converter reads, complete and broken, with
/// headings, footnotes and references that collide with each other.
/// </summary>
internal static class RandomMarkdown
{
    /// <summary>The most lines.</summary>
    private const int MaximumLines = 24;

    /// <summary>The most inline pieces on a line.</summary>
    private const int MaximumPieces = 4;

    /// <summary>The ways a line starts.</summary>
    private static readonly string[] Starts =
    [
        string.Empty, string.Empty, string.Empty, "# ", "## ", "###### ", "####### ", "#", "- ", "* ", "+ ", "1. ", "2) ", "123456789. ",
        "1234567890. ", "-", "> ", ">", "> > ", "> - ", "    ", "\t", "  ", "   - ", "      ", "```", "````", "~~~", "``", "> ```",
    ];

    /// <summary>Whole lines that make blocks of their own.</summary>
    private static readonly string[] Lines =
    [
        string.Empty, "   ", "===", "---", "- - -", "* * *", "___", "**", "=", "a", "a-1", "# a", "# a-1", "Title *x*", "```", "~~~ lang", "``` `",
        "| a | b |", "a | b", "|---|---|", "---|:-:|--:", "| :- |", "| x \\| y | z |", "| a |", "|", "<div>", "<!-- comment -->", "</p>",
        "<?pi?>", "<http://example.test>", "<", "<1>", "[ref]: http://example.test \"Title\"", "[ref]: <http://example.test/other>",
        "[empty]: <>", "[hash]: #", "[^n]: A note", "[^n]: Second note", "    continued note", "[^self]: again [^self]", "[^a]: see [^b]",
        "[^b]: and [^a]", "[^long]: one", "[x]:", "[a]b]: c", "]: x", "[]: y", "12", "-", "Chain [^c1]\n\n[^c1]: then [^c2]\n\n[^c2]: then [^c3]\n\n[^c3]: end",
    ];

    /// <summary>Inline pieces, complete and broken.</summary>
    private static readonly string[] Pieces =
    [
        "text", "more words", " ", "  ", "*em*", "**strong**", "***both***", "_under_", "__double__", "~~struck~~", "~one~", "a*b*c",
        "snake_case_name", "*", "**open", "_ x", "`code`", "`` a`b ``", "` padded `", "`open", "```x```", "*`a*`*", "\\*", "\\", "\\a",
        "![picture](pic.png)", "![remote](http://example.test/a.png \"Title\")", "![](data:image/png)", "![bad](x", "![",
        "[link](http://example.test)", "[titled](<http://example.test/> 'T')", "[anchor](#a)", "[none](#)", "[empty]()", "[angle](<>)",
        "[script](javascript:alert(1))", "[file](file:///x)", "[relative](docs/page.md)", "[scheme](x/y:z)", "[ref]", "[ref][]",
        "[text][ref]", "[hash]", "[empty]", "[nope][x]", "[^n]", "[^self]", "[^a]", "[^long]", "[^missing]", "[^",
        "<http://example.test>", "<javascript:x>", "<someone@example.test>", "<span>", "</em>", "<x y>", "< not", "<>", "<abc",
        "[open", "](", "[nested [brackets]](u)", "[`]`](u)", "!", "a\\", "\\\\", "| cell ", "Heading", "word-",
    ];

    /// <summary>Makes a document.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The Markdown.</returns>
    internal static string Create(Choices choices)
    {
        var text = new StringBuilder();
        var count = choices.Next(MaximumLines);
        for (var i = 0; i < count; i++)
        {
            AppendLine(choices, text);
        }

        return text.ToString();
    }

    /// <summary>Appends a line.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="text">The document.</param>
    private static void AppendLine(Choices choices, StringBuilder text)
    {
        if (choices.Flag())
        {
            _ = text.Append(choices.Pick(Lines)).Append('\n');
            return;
        }

        _ = text.Append(choices.Pick(Starts));
        var pieces = choices.Next(MaximumPieces);
        for (var j = 0; j <= pieces; j++)
        {
            _ = text.Append(choices.Pick(Pieces));
        }

        _ = text.Append(choices.Uncommon() ? "  \n" : "\n");
    }
}
