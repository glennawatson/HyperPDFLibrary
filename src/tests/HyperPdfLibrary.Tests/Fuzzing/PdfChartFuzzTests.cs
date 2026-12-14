// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Charts;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks chart descriptions, validation and vector output for generated series.</summary>
public sealed class PdfChartFuzzTests
{
    /// <summary>The width and height of a chart with room for all labels.</summary>
    private const int PageSize = 400;

    /// <summary>The axis and legend font size in points.</summary>
    private const int FontSize = 10;

    /// <summary>The maximum number of values per series.</summary>
    private const int Categories = 6;

    /// <summary>The number of series needed to use every marker shape.</summary>
    private const int SeriesCount = 4;

    /// <summary>The number of sets of charts generated per test.</summary>
    private const int Samples = 64;

    /// <summary>The category used in single-value validation cases.</summary>
    private static readonly string[] SingleCategory = ["Category"];

    /// <summary>All chart kinds draw valid pages for variable-length series and fit the labels to the requested box.</summary>
    [Test]
    public void ChartsProduceReadablePages() =>
        Gen.Select(Gen.SByte.Array[1, Categories], Gen.Bool, Gen.Bool, Gen.OneOf(1, FontSize, PageSize), Gen.OneOf(1, FontSize, PageSize))
            .Sample(
                static (values, legend, labels, width, height) =>
                {
                    var creator = new PdfDocumentCreator(new());
                    var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
                    var palette = labels ? PdfChartPalette.Accessible : ReadOnlyMemory<PdfCanvasColor>.Empty;
                    var style = new PdfChartStyle(font, FontSize) { ShowLegend = legend, ShowValues = labels, Palette = palette };
                    foreach (var kind in Enum.GetValues<PdfChartKind>())
                    {
                        var chart = MakeChart(kind, values, labels ? "Results" : string.Empty);
                        var canvas = creator.BeginPage(PageSize, PageSize);
                        try
                        {
                            canvas.DrawChart(chart, style, new(0, 0, width, height));
                            _ = canvas.Finish();
                        }
                        finally
                        {
                            canvas.Dispose();
                        }

                        if (!chart.Describe().Contains(chart.Series.Span[0].Name, StringComparison.Ordinal))
                        {
                            return false;
                        }
                    }

                    using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                    return document.PageCount == Enum.GetValues<PdfChartKind>().Length;
                },
                iter: Samples);

    /// <summary>Finite inputs and matching dimensions determine which series are drawable.</summary>
    [Test]
    public void ValidationMatchesDataShape() =>
        Gen.Select(Gen.Enum<PdfChartKind>(), Gen.OneOf(-1D, 0D, 1D, double.NaN, double.NegativeInfinity), Gen.Bool, Gen.Bool, Gen.Bool)
            .Sample(static (kind, number, category, series, value) =>
            {
                var names = category ? SingleCategory : [];
                double[] values = value ? [number] : [];
                PdfChartSeries[] rows = series ? [new("Series", values)] : [];
                var chart = new PdfChart(kind, string.Empty, names, rows);
                var allowed = category && series && value && double.IsFinite(number) && (number >= 0 || kind is not (PdfChartKind.Pie or PdfChartKind.Area));
                var description = chart.Describe();
                try
                {
                    chart.Validate();
                    return allowed && description.Contains(SingleCategory[0], StringComparison.Ordinal);
                }
                catch (ArgumentException)
                {
                    return !allowed;
                }
            });

    /// <summary>A flat series still yields an axis spanning its value, including a series consisting entirely of zeros.</summary>
    [Test]
    public void FlatScaleContainsValue() =>
        Gen.OneOf(Gen.Int, Gen.Const(0)).Sample(static value =>
        {
            var scale = ChartScale.Create(value, value);
            return scale.Minimum <= value && scale.Maximum >= value && scale.Step > 0 && scale.StepCount > 0
                && Math.Abs(scale.GetTick(0) - scale.Minimum) <= double.Epsilon && scale.GetFraction(value) is >= 0D and <= 1D;
        });

    /// <summary>Pie slices and stacked areas reject every negative finite value.</summary>
    [Test]
    public void PositiveOnlyChartsRejectNegativeValues() =>
        Gen.Select(Gen.OneOf(PdfChartKind.Pie, PdfChartKind.Area), Gen.Int[int.MinValue, -1]).Sample(static (kind, value) =>
        {
            var chart = new PdfChart(kind, string.Empty, SingleCategory, new PdfChartSeries[] { new("Series", new double[] { value }) });
            try
            {
                chart.Validate();
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        });

    /// <summary>Zero slices, signed bar and line labels, and empty legends can share a page without changing its size.</summary>
    [Test]
    public void EmptyPieAndSignedBarsFitPage() =>
        Gen.SByte[1, sbyte.MaxValue].Sample(
            static value =>
            {
                var creator = new PdfDocumentCreator(new());
                var style = new PdfChartStyle(creator.AddBuiltInFont(AppearanceFont.Helvetica), FontSize) { ShowValues = true };
                var canvas = creator.BeginPage(PageSize, PageSize);
                var pie = MakeChart(PdfChartKind.Pie, [0], string.Empty);
                var context = ChartContext.Create(pie, style);
                var box = new PdfCanvasBox(0, 0, PageSize, PageSize);
                try
                {
                    canvas.DrawChart(pie, style, box);
                    sbyte[] signed = [(sbyte)-value, value];
                    canvas.DrawChart(MakeChart(PdfChartKind.Column, signed, string.Empty), style, box);
                    canvas.DrawChart(MakeChart(PdfChartKind.Bar, signed, string.Empty), style, box);
                    var line = MakeChart(PdfChartKind.Line, signed, string.Empty);
                    canvas.DrawChart(line, style, box);
                    canvas.DrawChart(line, style with { ShowValues = false }, box);
                    _ = canvas.Finish();
                }
                finally
                {
                    canvas.Dispose();
                }

                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                return ChartLegend.GetHeight(context, ChartLegend.Layout(context, [], value)) == 0F && document.PageCount == 1;
            },
            iter: Samples);

    /// <summary>Builds four series sharing the generated categories and zero or signed data where the chart permits it.</summary>
    /// <param name="kind">The chart kind.</param>
    /// <param name="values">The sample values.</param>
    /// <param name="title">The title.</param>
    /// <returns>The chart.</returns>
    private static PdfChart MakeChart(PdfChartKind kind, sbyte[] values, string title)
    {
        var names = Enumerable.Range(1, values.Length).Select(static i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
        var data = values.Select(value => kind is PdfChartKind.Pie or PdfChartKind.Area ? Math.Abs((double)value) : value).ToArray();
        var series = Enumerable.Range(1, SeriesCount).Select(i => new PdfChartSeries(string.Create(CultureInfo.InvariantCulture, $"Series {i}"), data)).ToArray();
        return new(kind, title, names, series);
    }
}
