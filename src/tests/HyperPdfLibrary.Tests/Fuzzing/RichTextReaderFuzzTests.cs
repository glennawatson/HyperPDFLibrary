// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks streaming rich-text paragraph boundaries and inherited decoration across element and buffer boundaries.</summary>
public sealed class RichTextReaderFuzzTests
{
    /// <summary>A style this long spans more than one XML value chunk.</summary>
    private const int LongStyle = 1024;

    /// <summary>Gets the style bytes used as the snapshot's cache key.</summary>
    private static ReadOnlySpan<byte> StyleKey => "style"u8;

    /// <summary>Whitespace-only runs collapse, empty paragraphs end, and excessive nested spans are refused.</summary>
    [Test]
    public void NestedSpansRespectTheDepthLimit() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (deep, seed) =>
        {
            using var budget = FuzzInputs.Budget();
            var count = deep ? PdfLimits.MaxNesting + seed + 1 : 1;
            var start = string.Concat(Enumerable.Repeat("<span>", count));
            var end = string.Concat(Enumerable.Repeat("</span>", count));
            var xml = $"<?xml version='1.0'?><body><p/><p xml:space='preserve'> <b> </b>{start}x{end} </p></body>";
            var text = default(RichText);
            try
            {
                var accepted = RichTextReader.TryRead(xml, RichStyle.None, ref text, budget.Token);
                return accepted != deep && (deep || text.ToPlainText().Trim() == "x");
            }
            finally
            {
                text.Dispose();
            }
        });

    /// <summary>Inline empty elements are not paragraph breaks. The style on a span does not leak into its sibling.</summary>
    [Test]
    public void ParagraphAliasesAndInlineStylesKeepTheirBoundaries() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (explicitBreak, extra) =>
        {
            using var budget = FuzzInputs.Budget();
            var gap = new string(' ', LongStyle + extra);
            var tags = new[] { "p", "div", "li", "h1", "h2", "h3", "h4", "h5", "h6" };
            var segment = $"a<span/><strong><em><u><del>b</del></u></em></strong>{(explicitBreak ? "<br></br>" : "<br/>")}<![CDATA[c]]><s> </s>";
            var xml = $"<body style='{gap}text-align:right'>{string.Concat(tags.Select(tag => $"<{tag}>{segment}</{tag}>"))}</body>";
            var text = default(RichText);
            var copy = default(RichText);
            try
            {
                if (!RichTextReader.TryRead(xml.AsMemory(), RichStyle.None, ref text, budget.Token)
                    || text.ParagraphCount != tags.Length || text.ToPlainText() != string.Join('\n', Enumerable.Repeat("ab\nc", tags.Length)))
                {
                    return false;
                }

                var run = text.GetRun(1);
                if (!run.Style.Bold || !run.Style.Italic || !run.Style.StrikeOut || !run.Style.Underline || !text.GetText(run).SequenceEqual("b"))
                {
                    return false;
                }

                var source = Encoding.UTF8.GetBytes(xml);
                var cached = new RichTextSnapshot(source, StyleKey, ref text);
                return !cached.TryCopy([], StyleKey, ref copy) && !cached.TryCopy(source, [], ref copy)
                    && cached.TryCopy(source, StyleKey, ref copy) && copy.ToPlainText() == text.ToPlainText();
            }
            finally
            {
                text.Dispose();
                copy.Dispose();
            }
        });

    /// <summary>All three sources reject input above their documented limit before parsing it.</summary>
    [Test]
    public void OversizedValuesHaveNoParagraphs() =>
        Gen.Byte.Sample(
            static extra =>
            {
                using var budget = FuzzInputs.Budget();
                var str = new string(' ', RichTextReader.MaxCharacters + extra + 1);
                var text = default(RichText);
                try
                {
                    return !RichTextReader.TryRead(str, RichStyle.None, ref text, budget.Token)
                        && !RichTextReader.TryRead(str.AsMemory(), RichStyle.None, ref text, budget.Token)
                        && !RichTextReader.TryRead(new byte[str.Length * sizeof(char)], RichStyle.None, ref text, budget.Token)
                        && text.ParagraphCount == 0;
                }
                finally
                {
                    text.Dispose();
                }
            },
            iter: 1);
}
