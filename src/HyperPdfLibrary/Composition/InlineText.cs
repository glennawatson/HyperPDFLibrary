// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace HyperPdfLibrary.Composition;

/// <summary>Gets the plain text of inlines, for captions, contents entries and descriptions.</summary>
internal static class InlineText
{
    /// <summary>Gets the plain text of inlines: runs and the text of links, with tabs and breaks as spaces.</summary>
    /// <param name="inlines">The inlines.</param>
    /// <returns>The text, trimmed.</returns>
    internal static string Of(IReadOnlyList<PdfInline> inlines)
    {
        var text = new StringBuilder();
        Append(text, inlines, 0);
        return text.ToString().Trim();
    }

    /// <summary>Adds the text of inlines.</summary>
    /// <param name="text">The text so far.</param>
    /// <param name="inlines">The inlines.</param>
    /// <param name="depth">How deep the inlines are nested in links.</param>
    private static void Append(StringBuilder text, IReadOnlyList<PdfInline> inlines, int depth)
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

                case PdfHyperlink link when depth < PdfLimits.MaxNesting:
                {
                    Append(text, link.Content, depth + 1);
                    break;
                }

                case PdfTab or PdfLineBreak:
                {
                    _ = text.Append(' ');
                    break;
                }

                case PdfInlineImage image:
                {
                    _ = text.Append(image.ActualText ?? string.Empty);
                    break;
                }

                case PdfMath math:
                {
                    _ = text.Append(math.GetText());
                    break;
                }
            }
        }
    }
}
