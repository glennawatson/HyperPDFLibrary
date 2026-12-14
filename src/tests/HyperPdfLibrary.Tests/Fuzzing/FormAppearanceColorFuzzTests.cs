// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that widget colours serialize the correct operands and select the stroke or fill operator.</summary>
public sealed class FormAppearanceColorFuzzTests
{
    /// <summary>The longest colour array tested includes one excess operand.</summary>
    private const int TooMany = FormAppearanceColor.CmykComponents + 1;

    /// <summary>Both widget and default appearance colours preserve the channel order.</summary>
    [Test]
    public void ColorOperandsAndOperatorsRoundTrip() =>
        Gen.Select(Gen.Int[0, TooMany], Gen.Byte, Gen.Bool).Sample(static (count, first, stroke) =>
        {
            var values = Enumerable.Range(first, count).Select(static n => (float)n).ToArray();
            var color = PdfArray.FromNumbers(null, values);
            var op = count switch
            {
                FormAppearanceColor.GrayComponents => "g",
                FormAppearanceColor.RgbComponents => "rg",
                FormAppearanceColor.CmykComponents => "k",
                _ => string.Empty,
            };
            var builder = default(PdfContentBuilder);
            try
            {
                var written = FormAppearanceColor.TryWriteColor(ref builder, color, stroke);
                if (op.Length == 0)
                {
                    return !written && builder.Length == 0;
                }

                var operands = string.Join(' ', values.Select(static n => n.ToString(CultureInfo.InvariantCulture)));
                var expected = $"{operands} {(stroke ? op.ToUpperInvariant() : op)}";
                var widget = Encoding.ASCII.GetString(builder.WrittenSpan).Trim();
                var start = builder.Length;
                var appearance = DefaultAppearance.Parse(Encoding.ASCII.GetBytes($"{operands} {op}"));
                if (stroke)
                {
                    appearance.Color.WriteStroke(ref builder);
                }
                else
                {
                    appearance.Color.WriteFill(ref builder);
                }

                return written && widget == expected && Encoding.ASCII.GetString(builder.WrittenSpan[start..]).Trim() == expected;
            }
            finally
            {
                builder.Dispose();
            }
        });
}
