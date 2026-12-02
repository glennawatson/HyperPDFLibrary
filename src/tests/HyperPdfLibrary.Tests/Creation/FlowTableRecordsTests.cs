// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Tests converting typed records to tables and saving them with the bundled flow fonts.</summary>
public sealed class FlowTableRecordsTests
{
    /// <summary>The number of records needed to fill more than one default page.</summary>
    private const int RecordCount = 48;

    /// <summary>Converts a lazy sequence once and preserves the column order, sizing, formatting and empty cells.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromRecords_FormatsValuesAndCopiesColumnSettings(CancellationToken cancellationToken)
    {
        const decimal amount = 1234.50M;
        const int width = 90;
        var enumerations = 0;
        var selections = 0;
        var culture = CultureInfo.GetCultureInfo("de-DE");
        var column = PdfTableColumn<decimal?>.Formatted(
            "Total",
            value =>
            {
                selections++;
                return value;
            },
            "N2",
            culture) with
        {
            Alignment = PdfTableAlignment.Right,
            Width = PdfTableColumnWidth.Fixed(width),
        };

        var table = PdfFlowTable.FromRecords(Amounts(), [column], cancellationToken);

        await Assert.That(enumerations).IsEqualTo(1);
        const int bodyRows = 2;
        await Assert.That(selections).IsEqualTo(bodyRows);
        await Assert.That(table.FillAvailableWidth).IsTrue();
        await Assert.That(table.HeaderRows).IsEqualTo(1);
        await Assert.That(table.ColumnSizing[0]).IsEqualTo(column.Width);
        await Assert.That(table.ColumnAlignments[0]).IsEqualTo(PdfTableAlignment.Right);
        await Assert.That(table.Rows[0].Cells[0].Text).IsEqualTo("Total");
        await Assert.That(table.Rows[1].Cells[0].Text).IsEqualTo("1.234,50");
        await Assert.That(table.Rows[^1].Cells[0].Text).IsEmpty();

        IEnumerable<decimal?> Amounts()
        {
            enumerations++;
            yield return amount;
            yield return null;
        }
    }

    /// <summary>Returns the declared headers even when there are no data records.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromRecords_EmptyInputKeepsTheHeader(CancellationToken cancellationToken)
    {
        var table = PdfFlowTable.FromRecords<string>([], [new("Name", static name => name)], cancellationToken);

        await Assert.That(table.Rows.Count).IsEqualTo(1);
        await Assert.That(table.Rows[0].Cells[0].Text).IsEqualTo("Name");
    }

    /// <summary>Rejects a bad column schema and checks cancellation before and between records.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromRecords_ValidatesAndCancelsBeforeConsumingMoreRecords()
    {
        using var cancellation = new CancellationTokenSource();
        var column = new PdfTableColumn<int>("Number", _ =>
        {
            cancellation.Cancel();
            return "first record";
        });
        var moves = 0;

        await Assert.That(() => PdfFlowTable.FromRecords(Records(), [], cancellation.Token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(moves).IsEqualTo(0);
        await Assert.That(() => PdfFlowTable.FromRecords(Records(), [column], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(moves).IsEqualTo(1);
        await Assert.That(() => PdfFlowTable.FromRecords(Records(), [column], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(moves).IsEqualTo(1);

        IEnumerable<int> Records()
        {
            moves++;
            yield return 0;
            moves++;
            yield return 1;
        }
    }

    /// <summary>Shades the header and second body row without overriding a cell or changing the original table.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithRowShading_PreservesCellOverridesAndTheOriginal(CancellationToken cancellationToken)
    {
        var table = new PdfFlowTable(
            [
                PdfTableRow.FromText("Name", "Status"),
                PdfTableRow.FromText("First", "Ready"),
                new([new("Second"), new("Blocked") { BackgroundColor = PdfRgbColor.Black }]),
            ]);

        var shaded = table.WithRowShading(PdfRgbColor.White, PdfRgbColor.White, cancellationToken);

        await Assert.That(table.Rows[0].Cells[0].BackgroundColor).IsNull();
        await Assert.That(shaded.Rows[0].Cells[0].BackgroundColor).IsEqualTo(PdfRgbColor.White);
        await Assert.That(shaded.Rows[1].Cells[0].BackgroundColor).IsNull();
        await Assert.That(shaded.Rows[^1].Cells[0].BackgroundColor).IsEqualTo(PdfRgbColor.White);
        await Assert.That(shaded.Rows[^1].Cells[^1].BackgroundColor).IsEqualTo(PdfRgbColor.Black);
    }

    /// <summary>Applies the report preset without replacing data-driven cell colours or the formatted text.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithStyle_PreservesConditionalFormattingFromNamedRecords(CancellationToken cancellationToken)
    {
        const decimal amount = 5M;
        var preset = PdfFlowTableStyle.Report;
        var normal = new Balance(amount);
        var overdrawn = new Balance(-amount);
        var column = PdfTableColumn<Balance>.Formatted("Balance", static balance => balance.Amount, "F2") with
        {
            StyleCell = static (balance, cell) => balance.Amount < 0M ? cell with { BackgroundColor = PdfRgbColor.Black, TextColor = PdfRgbColor.White } : cell,
        };

        var table = PdfFlowTable.FromRecords([normal, overdrawn], [column], cancellationToken).WithStyle(preset, cancellationToken);

        await Assert.That(table.BorderMode).IsEqualTo(PdfTableBorderMode.Horizontal);
        await Assert.That(table.Border).IsEqualTo(preset.Border);
        await Assert.That(table.CellPadding).IsEqualTo(preset.CellPadding);
        await Assert.That(table.Rows[0].Cells[0].BackgroundColor).IsEqualTo(preset.HeaderBackground);
        await Assert.That(table.Rows[0].Cells[0].TextColor).IsEqualTo(preset.HeaderTextColor);
        await Assert.That(table.Rows[^1].Cells[0].BackgroundColor).IsEqualTo(PdfRgbColor.Black);
        await Assert.That(table.Rows[^1].Cells[0].TextColor).IsEqualTo(PdfRgbColor.White);
        await Assert.That(table.Rows[^1].Cells[0].Text).IsEqualTo("-5.00");
    }

    /// <summary>Projects named value-tuple fields without requiring a record or a custom data type.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromRecords_ProjectsValueTuples(CancellationToken cancellationToken)
    {
        var table = PdfFlowTable.FromRecords<(string Name, int Quantity)>(
            [("Pens", 1)],
            [new("Item", static item => item.Name), PdfTableColumn<(string Name, int Quantity)>.Formatted("Quantity", static item => item.Quantity, "D2")],
            cancellationToken);

        await Assert.That(table.Rows[^1].Cells[0].Text).IsEqualTo("Pens");
        await Assert.That(table.Rows[^1].Cells[1].Text).IsEqualTo("01");
    }

    /// <summary>Saves and reopens a report whose data continues onto another page under the same column heading.</summary>
    /// <param name="cancellationToken">Cancels the layout, write and read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AddFlow_SavesPaginatedRecordsWithRepeatedHeader(CancellationToken cancellationToken)
    {
        var creator = new PdfDocumentCreator(new() { Title = "Sales report", Language = "en", Tagged = true });
        var table = PdfFlowTable.FromRecords(
            Enumerable.Range(1, RecordCount),
            [PdfTableColumn<int>.Formatted("Record", static value => value, "'ID-'000")],
            cancellationToken);

        var pages = creator.AddFlow([new PdfFlowHeading(1, "Sales report"), table], cancellationToken);
        await using var output = new MemoryStream();
        _ = await creator.SaveAsync(output, cancellationToken);

        using var document = await PdfDocumentReader.OpenAsync(output.ToArray(), null, cancellationToken);
        var first = await PdfDocumentText.GetTextPageAsync(document, 0, cancellationToken);
        var last = await PdfDocumentText.GetTextPageAsync(document, document.PageCount - 1, cancellationToken);
        var root = PdfDocumentTagged.GetStructureTree(document)!.Roots[0];
        var taggedTable = root.Kids.Single(static kid => kid.Element?.RawType == "Table").Element!;
        var headerCells = taggedTable.Kids.SelectMany(static row => row.Element!.Kids).Count(static kid => kid.Element?.RawType == "TH");

        await Assert.That(pages).IsGreaterThan(1);
        await Assert.That(document.PageCount).IsEqualTo(pages);
        await Assert.That(headerCells).IsEqualTo(1);
        await Assert.That(first.Text).Contains("ID-001");
        await Assert.That(last.Text).Contains("Record");
        await Assert.That(last.Text).Contains("ID-048");
    }

    /// <summary>One account balance in the report test.</summary>
    /// <param name="Amount">The balance, which can be negative.</param>
    [DebuggerDisplay("{Amount}")]
    private sealed record Balance(decimal Amount);
}
