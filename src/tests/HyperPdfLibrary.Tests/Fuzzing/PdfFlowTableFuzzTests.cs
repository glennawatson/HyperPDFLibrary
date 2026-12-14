// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks projection of generated records into sized, formatted and shaded table cells.</summary>
public sealed class PdfFlowTableFuzzTests
{
    /// <summary>The number of columns in the record table.</summary>
    private const int Columns = 2;

    /// <summary>Formatting is culture-aware; explicit cell colours survive header and alternating-row shading.</summary>
    /// <param name="cancellationToken">Cancels projection and shading.</param>
    [Test]
    public void GeneratedRecordsKeepColumnPolicies(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array, Gen.Bool, Gen.Bool, Gen.Enum<PdfTableAlignment>()).Sample((records, withStyle, fixedWidth, alignment) =>
        {
            var culture = CultureInfo.GetCultureInfo("de-DE");
            var width = fixedWidth ? PdfTableColumnWidth.Fixed(Columns) : PdfTableColumnWidth.Relative(Columns);
            var text = new PdfTableColumn<byte>("Name", static x => x == 0 ? null : $"N{x}") { Alignment = alignment, Width = width };
            var number = PdfTableColumn<byte>.Formatted("Price", static x => x, "N2", culture) with
            {
                StyleCell = withStyle ? static (_, cell) => cell with { BackgroundColor = PdfRgbColor.Black } : null,
            };
            var table = PdfFlowTable.FromRecords(records, [text, number], cancellationToken);
            var styled = table.WithRowShading(PdfRgbColor.Black, PdfRgbColor.White, cancellationToken);
            if (styled.Rows.Count != records.Length + 1 || !styled.FillAvailableWidth || styled.HeaderRows != 1 || styled.ColumnSizing[0] != width || styled.ColumnAlignments[0] != alignment
                || styled.Rows[0].Cells[0].Text != text.Header || styled.Rows[0].Cells[1].Text != number.Header || styled.Rows[0].Cells[1].BackgroundColor != PdfRgbColor.Black)
            {
                return false;
            }

            for (var index = 0; index < records.Length; index++)
            {
                var cells = styled.Rows[index + 1].Cells;
                var source = records[index];
                PdfRgbColor? shade = (index & 1) != 0 ? PdfRgbColor.White : null;
                var ink = withStyle ? PdfRgbColor.Black : shade;
                if (cells[0].Text != (source == 0 ? string.Empty : $"N{source}") || cells[1].Text != source.ToString("N2", culture)
                    || cells[0].BackgroundColor != shade || cells[1].BackgroundColor != ink)
                {
                    return false;
                }
            }

            return table.Rows[0].Cells[0].BackgroundColor is null
                && PdfTableColumn<byte>.Formatted("Hex", static x => x, "X2").TextSelector(byte.MaxValue) == "FF";
        });

    /// <summary>A column can have only a known width policy and all explicit widths must be positive and finite.</summary>
    [Test]
    public void ColumnWidthsRejectInvalidValues() =>
        Gen.Select(Gen.OneOf(float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0F, -1F, 1F), Gen.Bool, Gen.Bool).Sample(static (width, fixedWidth, known) =>
        {
            try
            {
                var value = fixedWidth ? PdfTableColumnWidth.Fixed(width) : PdfTableColumnWidth.Proportional(width);
                var kind = known ? value.Kind : (PdfTableColumnWidthKind)(-1);
                (value with { Kind = kind }).Validate();
                return known && float.IsFinite(width) && width > 0;
            }
            catch (ArgumentOutOfRangeException)
            {
                return !known || !float.IsFinite(width) || width <= 0;
            }
        });
}
