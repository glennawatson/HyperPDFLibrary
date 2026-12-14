// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Lays a whole document out on pages: sections in turn, each on a new page, a continuing page or the next odd or even page,
/// with the room headers, footers and footnotes take, in one or more columns.
/// </summary>
[DebuggerDisplay("DocumentLayout: {Pages.Count} pages")]
internal sealed class DocumentLayout : IPager
{
    /// <summary>Page sizes and margins closer than this are the same.</summary>
    private const float SizeTolerance = 0.01F;

    /// <summary>The document and its styles.</summary>
    private readonly LayoutEnv _env;

    /// <summary>Cancels the layout.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The sections, as laid out.</summary>
    private readonly List<SectionInfo> _sections = [];

    /// <summary>The section being laid out.</summary>
    private SectionInfo? _section;

    /// <summary>The number of pages in the section so far.</summary>
    private int _sectionPage;

    /// <summary>The number the last page showed.</summary>
    private int _display;

    /// <summary>The cursor, once the first page is started.</summary>
    private FlowCursor? _cursor;

    /// <summary>Initializes a new instance of the <see cref="DocumentLayout"/> class.</summary>
    /// <param name="env">The document and its styles.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    internal DocumentLayout(LayoutEnv env, CancellationToken cancellationToken)
    {
        _env = env;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Gets the pages, in order.</summary>
    internal List<PagePlan> Pages { get; } = [];

    /// <inheritdoc/>
    public void StartPage(FlowCursor cursor)
    {
        cursor.EndRegion(false);
        var info = Required.Value(_section);
        _sectionPage++;
        _display++;
        var page = AddPage(info);
        cursor.Page = page;
        cursor.Reset(GetGeometry(info, page));
    }

    /// <summary>Lays out every section.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal void Run()
    {
        var number = 0;
        var sections = _env.Document.Sections;
        foreach (var section in sections)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            number++;
            var info = new SectionInfo(number, section);
            LayoutSection(info, number == sections.Count);
        }

        if (_cursor is { } cursor)
        {
            cursor.EndRegion(false);
        }

        foreach (var info in _sections)
        {
            _env.Shared.Current.SectionPageCounts.Add(info.PageCount);
        }

        _env.Shared.Current.PageCount = Pages.Count;
        RegisterTargets();
    }

    /// <summary>Works out which header and footer a page has and how tall they are.</summary>
    /// <param name="info">The section.</param>
    /// <param name="sectionPage">The page's place in the section.</param>
    /// <param name="display">The number the page shows.</param>
    /// <returns>The header and footer and their heights.</returns>
    internal RunningSizes GetSizes(SectionInfo info, int sectionPage, int display)
    {
        var header = RunningContentSelector.SelectHeader(info.Section, sectionPage, display);
        var footer = RunningContentSelector.SelectFooter(info.Section, sectionPage, display);
        var width = info.Setup.PageWidth - info.Setup.MarginLeft - info.Setup.MarginRight - info.Setup.Gutter;
        return new(header, footer, MeasureRunning(header, width), MeasureRunning(footer, width));
    }

    /// <summary>Determines whether a section can continue on the page of the section before it.</summary>
    /// <param name="before">The setup of the section before.</param>
    /// <param name="next">The setup of the section that continues.</param>
    /// <returns><see langword="true"/> when the paper, orientation and side margins are the same.</returns>
    private static bool CanContinue(PdfPageSetup before, PdfPageSetup next) =>
        Same(before.PageWidth, next.PageWidth)
        && Same(before.PageHeight, next.PageHeight)
        && Same(before.MarginLeft, next.MarginLeft)
        && Same(before.MarginRight, next.MarginRight)
        && Same(before.Gutter, next.Gutter)
        && before.MirrorMargins == next.MirrorMargins;

    /// <summary>Determines whether two sizes are the same, allowing for rounding.</summary>
    /// <param name="a">The first size.</param>
    /// <param name="b">The second size.</param>
    /// <returns><see langword="true"/> when they differ by less than the tolerance.</returns>
    private static bool Same(float a, float b) => MathF.Abs(a - b) < SizeTolerance;

    /// <summary>
    /// Records the named places the pass drew, with their pages, and the headings and captions a table of contents lists, in
    /// page order. This is done once the pages are known, because content in table cells is laid out before its page is.
    /// </summary>
    private void RegisterTargets()
    {
        foreach (var page in Pages)
        {
            foreach (var command in page.Commands)
            {
                if (command is DestinationCommand destination)
                {
                    RegisterTarget(page, destination);
                }
            }
        }
    }

    /// <summary>Records one named place and the contents entry it makes.</summary>
    /// <param name="page">The page it is on.</param>
    /// <param name="destination">The place.</param>
    private void RegisterTarget(PagePlan page, DestinationCommand destination)
    {
        _ = _env.RegisterTarget(new(destination.Name, page.Number, page.Label) { Label = destination.Label, Number = destination.Number, Text = destination.Text });
        if (destination.EntryLevel <= 0)
        {
            return;
        }

        // Captions give their entry text, and headings, the only other entries, give their text.
        var text = destination.EntryText ?? Required.Value(destination.Text);
        _env.Shared.Current.Entries.Add(new(destination.EntryKind, destination.EntryLevel, text, destination.Name, page.Number, page.Label));
    }

    /// <summary>Measures a header or footer.</summary>
    /// <param name="content">The content, or <see langword="null"/> for none.</param>
    /// <param name="width">The width of the text area.</param>
    /// <returns>The height in points, zero for none.</returns>
    private float MeasureRunning(PdfRunningContent? content, float width) =>
        content is null ? 0F : StackLayout.Build(_env.WithoutTags(), content.Blocks, width, PdfArtifactKind.Pagination, new(0F, null, null), _cancellationToken).Height;

    /// <summary>Lays out one section: starts it where its break says and flows its blocks.</summary>
    /// <param name="info">The section.</param>
    /// <param name="last">Whether it is the last section, after which the endnotes not yet shown are gathered.</param>
    private void LayoutSection(SectionInfo info, bool last)
    {
        var previous = _section;
        _sections.Add(info);
        _env.SectionNumber = info.Number;
        if (info.Section.RestartEndnotes)
        {
            _env.EndnoteNumber = 0;
        }

        if (_cursor is { } cursor && previous is not null)
        {
            StartAfter(cursor, previous, info);
        }
        else
        {
            _section = info;
            StartFirst(info);
        }

        var items = new Flattener(_env).Flatten(info.Section.Blocks, new(0F, null, null));
        if (last && _env.IsPrimary)
        {
            // The list is made when it is reached, from the endnotes no list has shown yet, so it draws nothing when there are none.
            items.AddRange(new Flattener(_env).Flatten([new PdfEndnoteList { Title = _env.Document.EndnotesTitle }], new(0F, null, null)));
        }

        FlowEngine.Run(items, Required.Value(_cursor), _cancellationToken);

        // Footnote parts carried past the last line have no content left to make the pages they continue on.
        while (last && Required.Value(_cursor) is { CarriedNotes.Count: > 0 } carrying)
        {
            carrying.BreakPage();
        }

        Required.Value(_cursor).EndRegion(info.Section.Columns?.Balance == true);
        info.PageCount = _sectionPage;
    }

    /// <summary>Starts the first page of the document.</summary>
    /// <param name="info">The first section.</param>
    private void StartFirst(SectionInfo info)
    {
        _sectionPage = 1;
        _display = info.Setup.StartPageNumber ?? 1;
        var page = AddPage(info);
        var geometry = GetGeometry(info, page);
        _cursor = new(_env, page, geometry, this) { Columns = info.Section.Columns };
        _cursor.Reset(geometry);
    }

    /// <summary>Starts a section after another, on the same page or a new one as its break says.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="previous">The section before.</param>
    /// <param name="info">The section.</param>
    private void StartAfter(FlowCursor cursor, SectionInfo previous, SectionInfo info)
    {
        var kind = info.Section.Break;
        if (kind == PdfSectionBreak.Continuous && !CanContinue(previous.Setup, info.Setup))
        {
            var message = $"Section {info.Number} changes the paper or side margins, so it starts on a new page instead of continuing.";
            _env.Report(PdfComposeIssue.SectionBreakChanged, PdfComposeSeverity.Information, message, null, cursor.Page.Number);
            kind = PdfSectionBreak.NextPage;
        }

        if (kind == PdfSectionBreak.Continuous)
        {
            // The shared page keeps the section before as its own; the new section counts it as its first page.
            cursor.EndRegion(true);
            _section = info;
            _sectionPage = 1;
            if (info.Setup.StartPageNumber is { } start)
            {
                _display = start;
            }

            cursor.Columns = info.Section.Columns;
            SetFields(info, cursor.Page);
            cursor.StartRegion(cursor.Y);
            return;
        }

        cursor.EndRegion(false);
        if (kind is PdfSectionBreak.OddPage or PdfSectionBreak.EvenPage && NeedsBlank(kind))
        {
            AddBlank(previous, info);
        }

        _section = info;
        _sectionPage = 1;
        _display = info.Setup.StartPageNumber ?? (_display + 1);
        var page = AddPage(info);
        cursor.Page = page;
        cursor.Columns = info.Section.Columns;
        cursor.Reset(GetGeometry(info, page));
    }

    /// <summary>Determines whether a blank page is needed so the next page is odd or even as a break asks.</summary>
    /// <param name="kind">The break.</param>
    /// <returns><see langword="true"/> when the next page would be on the wrong side.</returns>
    private bool NeedsBlank(PdfSectionBreak kind)
    {
        var nextIsOdd = ((Pages.Count + 1) & 1) == 1;
        return kind == PdfSectionBreak.OddPage ? !nextIsOdd : nextIsOdd;
    }

    /// <summary>Adds a blank page to the section before, numbered as one of its pages.</summary>
    /// <param name="previous">The section before.</param>
    /// <param name="info">The section that needs the blank page.</param>
    private void AddBlank(SectionInfo previous, SectionInfo info)
    {
        _section = previous;
        _sectionPage++;
        _display++;
        var blank = AddPage(previous);
        blank.IsBlank = true;
        blank.ShowsRunningContent = info.Section.RunningContentOnBlankPages;
        previous.PageCount = _sectionPage;
    }

    /// <summary>Adds a page to the document and sets the values its fields show.</summary>
    /// <param name="info">The section the page belongs to.</param>
    /// <returns>The page.</returns>
    private PagePlan AddPage(SectionInfo info)
    {
        var page = new PagePlan(Pages.Count + 1, info, _sectionPage, _display);
        Pages.Add(page);
        SetFields(info, page);
        return page;
    }

    /// <summary>Sets the values fields show on a page, with the counts the pass before found.</summary>
    /// <param name="info">The section being laid out.</param>
    /// <param name="page">The page.</param>
    private void SetFields(SectionInfo info, PagePlan page)
    {
        var previous = _env.Shared.Previous;
        var pageCount = previous?.PageCount is > 0 and var known ? known : page.Number;

        // A finished pass counts the pages of every section, so an earlier pass has this one.
        var sectionCount = previous?.SectionPageCounts[info.Number - 1] ?? _sectionPage;
        _env.Fields = new(_display, info.Setup.PageNumberFormat, pageCount, info.Number, sectionCount, _env.Now, _env.Document.Title, _env.Document.Author)
        {
            PhysicalNumber = page.Number,
            Shared = _env.Shared,
        };
    }

    /// <summary>Works out the text area of a page from its section's setup and the room its header and footer take.</summary>
    /// <param name="info">The section.</param>
    /// <param name="page">The page.</param>
    /// <returns>The text area.</returns>
    private PageGeometry GetGeometry(SectionInfo info, PagePlan page)
    {
        var sizes = GetSizes(info, page.SectionPage, page.DisplayNumber);
        var geometry = PageGeometry.For(info.Setup, page.Number, sizes.HeaderHeight, sizes.FooterHeight);
        if (geometry.Width <= 1F || geometry.Height <= 1F)
        {
            var message = $"The margins, header and footer of section {info.Number} leave no room for text on page {page.Number}.";
            _env.Report(PdfComposeIssue.InvalidGeometry, PdfComposeSeverity.Error, message, null, page.Number);
        }

        return geometry;
    }
}
