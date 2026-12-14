// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the plain text recovered from a form's XHTML value.</summary>
public sealed class RichTextWriterFuzzTests
{
    /// <summary>Every paragraph preserves significant spaces and escaped XML characters, even at a line boundary.</summary>
    [Test]
    public void ParagraphsPreserveSpacingAndEscapeText() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.OneOf("\r\n", "\n", "\r")).Sample(static (suffix, styled, separator) =>
        {
            var value = suffix.ToString(CultureInfo.InvariantCulture);
            foreach (var sample in new[] { "X ", " X", "X  Y", "X\tY", "XY", "<&😀\0" })
            {
                var xml = RichTextWriter.Write($"{value}{separator}{sample}{separator}{value}", styled ? "  font-weight:bold; " : null);
                var cleaned = sample.Replace('\t', ' ').Replace("\0", string.Empty, StringComparison.Ordinal);
                if (PdfRichText.GetPlainText(xml) != $"{value}\n{cleaned}\n{value}")
                {
                    return false;
                }
            }

            return true;
        });
}
