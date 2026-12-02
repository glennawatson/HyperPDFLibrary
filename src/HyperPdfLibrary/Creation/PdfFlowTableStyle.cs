// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>A reusable palette, padding and border for a flowed table.</summary>
[DebuggerDisplay("PdfFlowTableStyle: {BorderMode}, {CellPadding} pt")]
public sealed record PdfFlowTableStyle
{
    /// <summary>The report header's dark blue background.</summary>
    private const uint ReportHeader = 0x1F334F;

    /// <summary>The light blue background of alternating body rows.</summary>
    private const uint ReportBand = 0xF0F5FA;

    /// <summary>The report's dark body text.</summary>
    private const uint ReportInk = 0x212E40;

    /// <summary>The muted blue of the horizontal rules.</summary>
    private const uint ReportRule = 0xC9D4E0;

    /// <summary>The report border width in points.</summary>
    private const float ReportRuleWidth = 0.5F;

    /// <summary>The report cell padding in points.</summary>
    private const float ReportPadding = 6F;

    /// <summary>Gets a report palette with a dark header, light row bands and thin horizontal rules.</summary>
    public static PdfFlowTableStyle Report { get; } = CreateReport();

    /// <summary>Gets the table's default text colour.</summary>
    public PdfRgbColor BodyTextColor { get; init; } = PdfRgbColor.Black;

    /// <summary>Gets the header text colour, or null to leave header cells' text colours unchanged.</summary>
    public PdfRgbColor? HeaderTextColor { get; init; }

    /// <summary>Gets the header background, or null to leave header backgrounds unchanged.</summary>
    public PdfRgbColor? HeaderBackground { get; init; }

    /// <summary>Gets the background of every second body row, or null to leave body backgrounds unchanged.</summary>
    public PdfRgbColor? AlternatingBodyBackground { get; init; }

    /// <summary>Gets the border stroke, or null to remove the border.</summary>
    public PdfStroke? Border { get; init; }

    /// <summary>Gets which lines to draw when the table has a border.</summary>
    public PdfTableBorderMode BorderMode { get; init; }

    /// <summary>Gets the padding on each side of a cell, in points.</summary>
    public float CellPadding { get; init; } = PdfFlowTable.DefaultPadding;

    /// <summary>Builds the report palette from packed RGB colours.</summary>
    /// <returns>The report style.</returns>
    private static PdfFlowTableStyle CreateReport()
    {
        var rule = PdfRgbColor.FromRgb24(ReportRule);
        return new()
        {
            HeaderTextColor = PdfRgbColor.White,
            HeaderBackground = PdfRgbColor.FromRgb24(ReportHeader),
            AlternatingBodyBackground = PdfRgbColor.FromRgb24(ReportBand),
            BodyTextColor = PdfRgbColor.FromRgb24(ReportInk),
            Border = new(rule.Red, rule.Green, rule.Blue, ReportRuleWidth),
            BorderMode = PdfTableBorderMode.Horizontal,
            CellPadding = ReportPadding,
        };
    }
}
