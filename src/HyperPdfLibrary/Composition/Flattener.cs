// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Charts;

namespace HyperPdfLibrary.Composition;

/// <summary>Turns blocks into flowable items, expanding lists into their paragraphs with labels and hanging indents.</summary>
[DebuggerDisplay("Flattener")]
internal sealed class Flattener
{
    /// <summary>The factor from pixels at 96 to the inch to points.</summary>
    private const float PixelsToPoints = 0.75F;

    /// <summary>The size in points of the text in charts that name no style.</summary>
    private const float ChartFontSize = 9F;

    /// <summary>How far inside the right edge a contents entry's page number ends, so rounding never wraps it.</summary>
    private const float TabEdgeGap = 0.01F;

    /// <summary>The document and its styles.</summary>
    private readonly LayoutEnv _env;

    /// <summary>Initializes a new instance of the <see cref="Flattener"/> class.</summary>
    /// <param name="env">The document and its styles.</param>
    internal Flattener(LayoutEnv env) => _env = env;

    /// <summary>Flattens blocks.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <param name="scope">Where the blocks are.</param>
    /// <returns>The items, in order.</returns>
    /// <exception cref="ArgumentException">A block is not supported.</exception>
    internal List<Flowable> Flatten(IReadOnlyList<PdfBlock> blocks, FlattenScope scope)
    {
        var items = new List<Flowable>();
        foreach (var block in blocks)
        {
            Add(items, block, scope);
        }

        return items;
    }

    /// <summary>Adds the items of one block.</summary>
    /// <param name="items">The items so far.</param>
    /// <param name="block">The block.</param>
    /// <param name="scope">Where the block is.</param>
    /// <exception cref="ArgumentException">The block is not supported.</exception>
    private void Add(List<Flowable> items, PdfBlock block, FlattenScope scope)
    {
        var start = items.Count;
        AddCore(items, block, scope);
        for (var i = start; i < items.Count; i++)
        {
            items[i].Block ??= block;
        }
    }

    /// <summary>Adds the items of one block, without marking where they came from.</summary>
    /// <param name="items">The items so far.</param>
    /// <param name="block">The block.</param>
    /// <param name="scope">Where the block is.</param>
    /// <exception cref="ArgumentException">The block is not supported.</exception>
    private void AddCore(List<Flowable> items, PdfBlock block, FlattenScope scope)
    {
        switch (block)
        {
            case PdfParagraph paragraph:
            {
                var styled = paragraph.Style is null && scope.DefaultStyle is { } style ? paragraph with { Style = style } : paragraph;
                if (block.Id is { } id)
                {
                    RecordTextReferences(id, paragraph.Inlines);
                }

                items.Add(new ParagraphFlow(_env, styled, new(scope.Indent, 0F, null, null), scope.Parent));
                break;
            }

            case PdfCaption caption:
            {
                AddCaption(items, caption, scope);
                break;
            }

            case PdfList list:
            {
                AddList(items, list, scope);
                break;
            }

            default:
            {
                items.Add(CreateItem(block, scope));
                break;
            }
        }
    }

    /// <summary>Makes the one item of a block that is not a paragraph, caption or list.</summary>
    /// <param name="block">The block.</param>
    /// <param name="scope">Where the block is.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">The block is not supported.</exception>
    private Flowable CreateItem(PdfBlock block, FlattenScope scope) => block switch
    {
        PdfTableOfContents contents => CreateContents(contents, scope),
        PdfEndnoteList endnotes => CreateEndnotes(endnotes, scope),
        PdfColumnBreak => new ColumnBreakFlow(),
        PdfCustomBlock custom => new CustomBlockFlow(_env, custom, scope),
        PdfGrid grid => new GridFlow(_env, grid, scope),
        PdfFrame frame => new FrameFlow(_env, frame, scope),
        PdfRule rule => new RuleFlow(rule, scope.Indent),
        PdfPageBreak => new PageBreakFlow(),
        _ => CreateFigure(block, scope),
    };

    /// <summary>Makes the item for an image, chart or barcode.</summary>
    /// <param name="block">The block.</param>
    /// <param name="scope">Where the block is.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">The block is not supported.</exception>
    private FigureFlow CreateFigure(PdfBlock block, FlattenScope scope) => new(_env, GetFigureSpec(block), scope.Indent, scope.Parent);

    /// <summary>Works out what a figure block needs.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The specification.</returns>
    /// <exception cref="ArgumentException">The block is not an image, chart or barcode.</exception>
    private FigureSpec GetFigureSpec(PdfBlock block) => block switch
    {
        PdfImageBlock image => new(
            image.Width,
            image.Height,
            image.Image.Width * PixelsToPoints,
            image.Image.Height * PixelsToPoints,
            image.Alignment,
            image.SpaceBefore,
            image.SpaceAfter,
            image.AlternativeText,
            (box, node, artifact) => new ImageCommand(node, artifact, image.Image, box)),
        PdfChartBlock chart => new(
            chart.Width,
            chart.Height,
            0F,
            0F,
            chart.Alignment,
            chart.SpaceBefore,
            chart.SpaceAfter,
            chart.AlternativeText ?? chart.Chart.Describe(),
            (box, node, artifact) => new ChartCommand(node, artifact, chart.Chart, chart.Style ?? CreateChartStyle(), box)),
        PdfBarcodeBlock barcode => new(
            barcode.Width,
            barcode.Height,
            0F,
            0F,
            barcode.Alignment,
            barcode.SpaceBefore,
            barcode.SpaceAfter,
            barcode.AlternativeText ?? barcode.Barcode.Text,
            (box, node, artifact) => new BarcodeCommand(node, artifact, barcode.Barcode, barcode.Style ?? PdfBarcodeStyle.Default, box)),
        _ => throw new ArgumentException($"The block '{block}' is not supported.", nameof(block)),
    };

    /// <summary>Makes the style charts use when a chart block names none: the Normal style's typeface at a small size.</summary>
    /// <returns>The style.</returns>
    /// <exception cref="InvalidOperationException">The Normal style has no typeface.</exception>
    private PdfChartStyle CreateChartStyle()
    {
        var family = _env.Styles.Resolve(PdfStyleNames.Normal).Character.Family ?? throw new InvalidOperationException("The Normal style has no typeface.");
        return new(family.Regular, ChartFontSize);
    }

    /// <summary>Adds the items of a list: each list item's first paragraph carries its label, and the rest of its blocks follow, indented.</summary>
    /// <param name="items">The items so far.</param>
    /// <param name="list">The list.</param>
    /// <param name="scope">Where the list is.</param>
    private void AddList(List<Flowable> items, PdfList list, FlattenScope scope)
    {
        var listNode = _env.CreateNode("L", scope.Parent);
        var number = list.Start;
        foreach (var item in list.Items)
        {
            var itemNode = _env.CreateNode("LI", listNode);
            var label = list.Kind == PdfListKind.Bullet ? list.Bullet : NumberText.Format(number, list.NumberFormat) + list.NumberSuffix;
            number++;
            AddListItem(items, list, item, label, new(scope.Indent, itemNode, scope.DefaultStyle));
        }
    }

    /// <summary>Adds the items of one list item.</summary>
    /// <param name="items">The items so far.</param>
    /// <param name="list">The list.</param>
    /// <param name="item">The list item.</param>
    /// <param name="label">The bullet or number.</param>
    /// <param name="scope">Where the list item is, with its structure node as the parent.</param>
    private void AddListItem(List<Flowable> items, PdfList list, PdfListItem item, string label, FlattenScope scope)
    {
        var labelNode = _env.CreateNode("Lbl", scope.Parent);
        var bodyNode = _env.CreateNode("LBody", scope.Parent);
        var style = list.Style ?? (list.Kind == PdfListKind.Bullet ? PdfStyleNames.ListBullet : PdfStyleNames.ListNumber);
        var adjust = new ParagraphAdjust(scope.Indent + list.Indent, list.Indent, label, labelNode);
        var rest = 0;
        if (item.Blocks.Count > 0 && item.Blocks[0] is PdfParagraph first)
        {
            items.Add(new ParagraphFlow(_env, first with { Style = first.Style ?? style }, adjust, bodyNode));
            rest = 1;
        }
        else
        {
            items.Add(new ParagraphFlow(_env, new PdfParagraph([]) { Style = style }, adjust, bodyNode));
        }

        var inner = new FlattenScope(scope.Indent + list.Indent, bodyNode, scope.DefaultStyle);
        for (var i = rest; i < item.Blocks.Count; i++)
        {
            Add(items, item.Blocks[i], inner);
        }
    }

    /// <summary>Records the targets whose text a target's text shows, for finding loops.</summary>
    /// <param name="name">The target's name.</param>
    /// <param name="inlines">The target's text.</param>
    private void RecordTextReferences(string name, IReadOnlyList<PdfInline> inlines)
    {
        if (!_env.IsPrimary)
        {
            return;
        }

        foreach (var inline in inlines)
        {
            if (inline is not PdfCrossReference { Display: PdfReferenceDisplay.Text or PdfReferenceDisplay.Label } reference)
            {
                continue;
            }

            ref var targets = ref CollectionsMarshal.GetValueRefOrAddDefault(_env.Shared.TextReferences, name, out _);
            targets ??= [];
            targets.Add(reference.Target);
        }
    }

    /// <summary>Adds a caption and the content it captions, kept on one page and grouped in the structure.</summary>
    /// <param name="items">The items so far.</param>
    /// <param name="caption">The caption.</param>
    /// <param name="scope">Where the caption is.</param>
    private void AddCaption(List<Flowable> items, PdfCaption caption, FlattenScope scope)
    {
        var number = NumberText.Format(_env.NextCaption(caption.Kind, caption.NumberBySection), caption.NumberFormat);
        var label = string.IsNullOrEmpty(caption.Kind) ? number : $"{caption.Kind} {number}";
        var group = caption.Content is null ? scope.Parent : _env.CreateNode("Div", scope.Parent);
        var destination = caption.Id ?? _env.NextOutlineName();
        if (caption.Id is { } id)
        {
            RecordTextReferences(id, caption.Inlines);
        }

        var inlines = new List<PdfInline>(caption.Inlines.Count + 1) { new PdfRun(label + caption.Separator) };
        inlines.AddRange(caption.Inlines);
        var paragraph = new PdfParagraph(inlines) { Style = caption.Style ?? PdfStyleNames.Caption };
        var info = new CaptionInfo(caption.Kind, label, number, InlineText.Of(caption.Inlines), destination);
        var adjust = new ParagraphAdjust(scope.Indent, 0F, null, null) { NodeType = "Caption" };
        var captionFlow = new ParagraphFlow(_env, paragraph, adjust, group) { Caption = info, Block = caption };
        if (caption.Content is not { } content)
        {
            items.Add(captionFlow);
            return;
        }

        var contentItems = new List<Flowable>();
        Add(contentItems, content, scope with { Parent = group });
        if (caption.Position == PdfCaptionPosition.Above)
        {
            captionFlow.ForceKeepWithNext = true;
            items.Add(captionFlow);
            items.AddRange(contentItems);
            return;
        }

        for (var i = 0; i < contentItems.Count; i++)
        {
            items.Add(i == contentItems.Count - 1 ? new KeepWithNextFlow(contentItems[i]) : contentItems[i]);
        }

        items.Add(captionFlow);
    }

    /// <summary>Makes the item of a table of contents or list of captions, whose entries come from the pass before.</summary>
    /// <param name="contents">The block.</param>
    /// <param name="scope">Where it is.</param>
    /// <returns>The item.</returns>
    private CompositeFlow CreateContents(PdfTableOfContents contents, FlattenScope scope)
    {
        _env.Shared.UsesForwardValues = true;
        var node = _env.CreateNode("TOC", scope.Parent);
        return new(cursor => BuildContents(contents, scope, node, cursor), node);
    }

    /// <summary>Makes the entries of a table of contents.</summary>
    /// <param name="contents">The block.</param>
    /// <param name="scope">Where it is.</param>
    /// <param name="node">The structure node of the list.</param>
    /// <param name="cursor">The cursor it is placed at, for its width.</param>
    /// <returns>The items.</returns>
    private List<Flowable> BuildContents(PdfTableOfContents contents, FlattenScope scope, StructNode? node, FlowCursor cursor)
    {
        var items = new List<Flowable>();
        if (contents.Title is { } title)
        {
            var heading = new PdfParagraph([new PdfRun(title)]) { Style = contents.TitleStyle ?? PdfStyleNames.GetHeading(1), Format = new() { OutlineLevel = 0 } };
            items.Add(new ParagraphFlow(_env, heading, new(scope.Indent, 0F, null, null), node) { ForceKeepWithNext = true });
        }

        var entries = SelectEntries(contents);
        if (entries.Count == 0 && _env.Shared.Previous is not null)
        {
            var message = contents.CaptionKind is { } kind ? $"A list of {kind} captions has no entries." : "A table of contents has no headings to list.";
            _env.Report(PdfComposeIssue.EmptyContents, PdfComposeSeverity.Information, message, contents.Id, 0);
        }

        var right = MathF.Max(1F, cursor.Width - scope.Indent - TabEdgeGap);
        foreach (var entry in entries)
        {
            var paragraph = CreateContentsEntry(contents, entry, right);
            items.Add(new ParagraphFlow(_env, paragraph, new(scope.Indent, 0F, null, null), _env.CreateNode("TOCI", node)));
        }

        return items;
    }

    /// <summary>Makes the paragraph of one entry of a table of contents.</summary>
    /// <param name="contents">The block.</param>
    /// <param name="entry">The heading or caption.</param>
    /// <param name="right">Where the page number's right edge goes.</param>
    /// <returns>The paragraph.</returns>
    private PdfParagraph CreateContentsEntry(PdfTableOfContents contents, ContentsEntry entry, float right)
    {
        var level = contents.CaptionKind is null ? Math.Max(1, entry.Level - contents.MinimumLevel + 1) : 1;
        var styleName = contents.EntryStyle ?? (_env.Styles.Contains($"TOC {level}") ? $"TOC {level}" : PdfStyleNames.Normal);

        // Entries keep their style's look rather than the underlined link colour.
        var plain = new PdfCharacterFormat { Underline = false, Color = _env.Styles.Resolve(styleName).Character.Color };
        List<PdfInline> inlines = contents.ShowPageNumbers
            ? [new PdfRun(entry.Text) { Format = plain }, PdfTab.Instance, new PdfRun(entry.PageLabel) { Format = plain }]
            : [new PdfRun(entry.Text) { Format = plain }];
        if (contents.Links)
        {
            inlines = [new PdfHyperlink(PdfLinkTarget.ToBookmark(entry.Destination), inlines) { Description = $"{entry.Text}, page {entry.PageLabel}" }];
        }

        var format = new PdfParagraphFormat
        {
            LeftIndent = (level - 1) * contents.LevelIndent,
            TabStops = [new PdfTabStop(right, PdfTabAlignment.Right, contents.Leader)],
            OutlineLevel = 0,
            KeepWithNext = false,
            PageBreakBefore = false,
        };
        return new(inlines) { Style = styleName, Format = format };
    }

    /// <summary>Picks the headings or captions a table of contents lists, from the pass before.</summary>
    /// <param name="contents">The block.</param>
    /// <returns>The entries, in document order.</returns>
    private List<ContentsEntry> SelectEntries(PdfTableOfContents contents)
    {
        var found = new List<ContentsEntry>();
        if (_env.Shared.Previous is not { } previous)
        {
            return found;
        }

        foreach (var entry in previous.Entries)
        {
            var wanted = contents.CaptionKind is { } kind
                ? string.Equals(entry.Kind, kind, StringComparison.Ordinal)
                : entry.Kind is null && entry.Level >= contents.MinimumLevel && entry.Level <= contents.MaximumLevel;
            if (wanted)
            {
                found.Add(entry);
            }
        }

        return found;
    }

    /// <summary>Makes the item of an endnote list, whose notes are the ones met before it.</summary>
    /// <param name="list">The block.</param>
    /// <param name="scope">Where it is.</param>
    /// <returns>The item.</returns>
    private CompositeFlow CreateEndnotes(PdfEndnoteList list, FlattenScope scope)
    {
        var node = _env.CreateNode("Div", scope.Parent);
        return new(_ => BuildEndnotes(list, scope, node), node);
    }

    /// <summary>Makes the items of an endnote list: its title and each note with its number linked back to the text.</summary>
    /// <param name="list">The block.</param>
    /// <param name="scope">Where it is.</param>
    /// <param name="node">The structure node of the list.</param>
    /// <returns>The items.</returns>
    private List<Flowable> BuildEndnotes(PdfEndnoteList list, FlattenScope scope, StructNode? node)
    {
        var items = new List<Flowable>();
        var notes = new List<PendingEndnote>(_env.Endnotes);
        _env.Endnotes.Clear();
        if (notes.Count == 0)
        {
            return items;
        }

        if (list.Title is { } title)
        {
            var heading = new PdfParagraph([new PdfRun(title)]) { Style = list.TitleStyle ?? PdfStyleNames.GetHeading(1) };
            items.Add(new ParagraphFlow(_env, heading, new(scope.Indent, 0F, null, null), node) { ForceKeepWithNext = true });
        }

        var style = _env.Styles.Contains("Endnote Text") ? "Endnote Text" : PdfStyleNames.FootnoteText;
        foreach (var note in notes)
        {
            var noteNode = _env.CreateNode("Note", node);
            var number = new PdfHyperlink(PdfLinkTarget.ToBookmark(note.ReferenceName), [new PdfRun(note.Label)]) { Description = $"Back to note {note.Label} in the text" };
            List<PdfInline> prefix = [new PdfBookmark(note.NoteName), number, new PdfRun(" ")];
            var blocks = note.Note.Content;
            var rest = 0;
            if (blocks.Count > 0 && blocks[0] is PdfParagraph first)
            {
                items.Add(new ParagraphFlow(_env, first with { Inlines = [.. prefix, .. first.Inlines], Style = first.Style ?? style }, new(scope.Indent, 0F, null, null), noteNode));
                rest = 1;
            }
            else
            {
                items.Add(new ParagraphFlow(_env, new PdfParagraph(prefix) { Style = style }, new(scope.Indent, 0F, null, null), noteNode));
            }

            for (var i = rest; i < blocks.Count; i++)
            {
                Add(items, blocks[i], new(scope.Indent, noteNode, style));
            }
        }

        return items;
    }
}
