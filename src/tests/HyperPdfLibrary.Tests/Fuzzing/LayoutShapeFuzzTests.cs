// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Lays out documents that always hold one arrangement, such as a page break at the top of a column or a table carried onto
/// the next page, with generated words and sizes.
/// </summary>
public sealed class LayoutShapeFuzzTests
{
    /// <summary>The number of documents.</summary>
    private const int Samples = 60;

    /// <summary>A distance at which single precision numbers are at least four points apart.</summary>
    private const float FarBelow = 4e7F;

    /// <summary>The fewest columns.</summary>
    private const int FewestColumns = 2;

    /// <summary>The most columns.</summary>
    private const int MostColumns = 3;

    /// <summary>The shortest page.</summary>
    private const int ShortestPage = 90;

    /// <summary>The tallest page.</summary>
    private const int TallestPage = 260;

    /// <summary>The fewest paragraphs of a cell too tall for any of the pages.</summary>
    private const int FewestParagraphs = 30;

    /// <summary>The most paragraphs of a cell.</summary>
    private const int MostParagraphs = 40;

    /// <summary>The longest word.</summary>
    private const int LongestWord = 8;

    /// <summary>The number of tab stop positions tried across the first few points of a line.</summary>
    private const int Stops = 40;

    /// <summary>The distance between those positions.</summary>
    private const float StopStep = 0.5F;

    /// <summary>The rows of the joined table: two headings and a body row, one body row, no rows, then all three again.</summary>
    private const int JoinedRows = 7;

    /// <summary>The words of paragraphs.</summary>
    private static readonly Gen<string> Word = Gen.Char['a', 'z'].Array[1, LongestWord].Select(static letters => new string(letters));

    /// <summary>A page break asked for at the top of any column, or part way down a page, is laid out.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task PageBreaksAtTheTopOfAnyColumnAreLaidOut(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[FewestColumns, MostColumns], Gen.Int[ShortestPage, TallestPage], Word).SampleAsync(
            async (columns, height, word) =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var broken = PdfParagraph.Of(word) with { Format = new() { PageBreakBefore = true } };
                var split = new PdfSection([broken, new PdfColumnBreak(), broken, PdfParagraph.Of(word) with { SpanColumns = true }, broken])
                {
                    Setup = CompositionKit.CreateSetup(height),
                    Columns = new(columns),
                };
                var plain = new PdfSection([broken, broken]) { Setup = CompositionKit.CreateSetup(height) };
                var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [split, plain]) { Title = "Fuzz", Author = "Fuzz" };
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                return report.PageCount > 1;
            },
            iter: Samples);

    /// <summary>Drawings, captions and tall cells that carry files are split and written.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task BlocksThatCarryFilesAreWritten(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[ShortestPage, TallestPage], Gen.Int[FewestParagraphs, MostParagraphs], Word, Gen.Bool).SampleAsync(
            async (height, paragraphs, word, tagged) =>
            {
                var creator = CompositionKit.CreateCreator(tagged);
                var paragraph = PdfParagraph.Of(word) with { AssociatedFiles = [new($"{word}.txt", new byte[1]) { MimeType = "text/plain" }] };
                var drawing = new PdfCustomBlock(new Square((float)height / MostColumns)) { AlternativeText = word, AssociatedFiles = paragraph.AssociatedFiles };
                var field = new PdfParagraph([new PdfFormField(PdfFieldType.Text, word)]);
                var cell = new PdfGridCell([.. Enumerable.Repeat<PdfBlock>(paragraph, paragraphs), drawing, field]);
                var grid = new PdfGrid([PdfGridColumn.Star(1F)], [new([cell])]);
                var composition = CompositionKit.Compose(creator, height, drawing, PdfCaption.Figure(paragraph, word), grid);
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                return report.PageCount > 1 && creator.ToArray().Length > 0;
            },
            iter: Samples);

    /// <summary>Tab stops too close for any leader mark, and far enough for some, are laid out.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task TabLeadersNarrowerThanTheirMarkAreWritten(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Single[0F, StopStep], Gen.Enum<PdfTabLeader>(), Gen.Enum<PdfTabAlignment>()).SampleAsync(
            async (offset, leader, alignment) =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var blocks = new PdfBlock[Stops];
                for (var i = 0; i < blocks.Length; i++)
                {
                    var position = offset + (i * StopStep);
                    blocks[i] = new PdfParagraph([new PdfRun("a"), PdfTab.Instance, new PdfRun("b")])
                    {
                        Format = new() { TabStops = [new(position, PdfTabAlignment.Left, PdfTabLeader.Dots), new(position + Stops, alignment, leader)] },
                    };
                }

                var report = await PdfComposer.ComposeAsync(creator, CompositionKit.Compose(creator, TallestPage, blocks), null, cancellationToken);
                return report.PageCount > 0;
            },
            iter: Samples);

    /// <summary>Printed fields with no value, a value and a secret value are written.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task PrintedFieldsOfEveryValueAreWritten(CancellationToken cancellationToken) =>
        Word.SampleAsync(
            async word =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var empty = new PdfFormField(PdfFieldType.Text, "empty");
                var secret = new PdfFormField(PdfFieldType.Text, "secret") { Value = word, Flags = PdfFieldFlags.Password };
                var shown = new PdfFormField(PdfFieldType.Text, "shown") { Value = word };
                var composition = CompositionKit.Compose(creator, TallestPage, new PdfParagraph([empty, secret, shown]));
                var options = new PdfComposeOptions { FormControls = PdfFormControlMode.PrintOnly };
                var report = await PdfComposer.ComposeAsync(creator, composition, options, cancellationToken);
                return report.PageCount > 0;
            },
            iter: Samples);

    /// <summary>
    /// A field pushed millions of points off the page gets no widget, while a field given no width is still recorded so
    /// that making the form refuses it.
    /// </summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task FieldsPushedOffThePageAreLeftOut(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Single[FarBelow, FarBelow + FarBelow], Word).SampleAsync(
            async (height, word) =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var lost = new PdfFormField(PdfFieldType.Text, word) { Height = 1F };
                var flat = new PdfFormField(PdfFieldType.Text, $"{word}2") { Width = 0F };
                var frame = new PdfFrame([new PdfCustomBlock(new Square(height)), new PdfParagraph([lost, flat])]);
                var report = await PdfComposer.ComposeAsync(creator, CompositionKit.Compose(creator, TallestPage, frame), null, cancellationToken);
                return report.FormWidgets.Single().Field == flat;
            },
            iter: Samples);

    /// <summary>A radio group with a button drawn twice and a chosen button with no value of its own is made.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task RadioGroupsWithRepeatedButtonsAreMade(CancellationToken cancellationToken) =>
        Word.SampleAsync(
            async word =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var repeated = new PdfFormField(PdfFieldType.RadioButton, "group") { ExportValue = word };
                var chosen = new PdfFormField(PdfFieldType.RadioButton, "group") { IsChecked = true };
                var composition = CompositionKit.Compose(creator, TallestPage, new PdfParagraph([repeated, repeated, chosen]));
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                return PdfComposer.AddFormFields(document, report, cancellationToken).Length == 1;
            },
            iter: Samples);

    /// <summary>A composed table is read from the whole page and a region holding the page, and from no region off it.</summary>
    /// <param name="cancellationToken">Cancels layout and reading.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task TablesAreReadFromTheRegionAskedFor(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[FewestColumns, MostColumns], Word).SampleAsync(
            async (columns, word) =>
            {
                var creator = CompositionKit.CreateCreator(true);
                var cells = Enumerable.Range(0, columns).Select(_ => new PdfGridCell([PdfParagraph.Of(word)])).ToArray();
                var grid = new PdfGrid([.. Enumerable.Repeat(PdfGridColumn.Star(1F), columns)], [new(cells), new(cells)]);
                _ = await PdfComposer.ComposeAsync(creator, CompositionKit.Compose(creator, TallestPage, grid), null, cancellationToken);
                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                var whole = PdfTableReader.Read(document, null, cancellationToken).Tables.Count;
                var inside = PdfTableReader.Read(document, new() { Region = new(0F, 0F, FarBelow, FarBelow) }, cancellationToken).Tables.Count;
                var outside = PdfTableReader.Read(document, new() { Region = new(-FarBelow, -FarBelow, -1F, -1F) }, cancellationToken).Tables.Count;
                return whole > 0 && inside == whole && outside == 0;
            },
            iter: Samples);

    /// <summary>
    /// A table carried over pages drops the headings it repeats, keeps the rows of a page that has only a heading row out,
    /// and keeps headings that differ.
    /// </summary>
    [Test]
    public void JoinedTablesDropRepeatedHeadings() =>
        Gen.Select(Gen.Int[1, MostColumns], Word, Word, Word).Sample(
            static (columns, first, second, body) =>
            {
                var builder = new CompositionBuilder(new() { JoinTablesAcrossPages = true });
                var heading = Row(PdfSemanticRole.TableHeaderCell, first, columns);
                var under = Row(PdfSemanticRole.TableHeaderCell, second, columns);
                var values = Row(PdfSemanticRole.TableCell, body, columns);
                builder.Add(Table(heading, under, values), 0, true, true);
                builder.Add(Table(heading, under, values), 1, true, true);
                builder.Add(Table(heading), FewestColumns, true, true);
                builder.Add(Table(Row(PdfSemanticRole.TableHeaderCell, $"{first}!", columns), under, values), MostColumns, true, true);
                builder.Finish();

                return builder.Blocks.Single() is PdfGrid grid && grid.Rows.Count == JoinedRows;
            },
            iter: Samples);

    /// <summary>Makes a row of cells that all read the same.</summary>
    /// <param name="role">The kind of cell.</param>
    /// <param name="text">What each reads.</param>
    /// <param name="columns">The number of cells.</param>
    /// <returns>The row.</returns>
    private static PdfSemanticNode Row(PdfSemanticRole role, string text, int columns)
    {
        var row = new PdfSemanticNode(PdfSemanticRole.TableRow, PdfNodeOrigin.Tagged, 0);
        for (var i = 0; i < columns; i++)
        {
            row.Add(new(role, PdfNodeOrigin.Tagged, 0) { Text = text });
        }

        return row;
    }

    /// <summary>Makes a table of some rows.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The table.</returns>
    private static PdfSemanticNode Table(params ReadOnlySpan<PdfSemanticNode> rows)
    {
        var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
        foreach (var row in rows)
        {
            table.Add(row);
        }

        return table;
    }

    /// <summary>Draws a filled square.</summary>
    /// <param name="side">The length of a side.</param>
    private sealed class Square(float side) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(side, side);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, side, side), PdfCanvasColor.Black);
    }
}
