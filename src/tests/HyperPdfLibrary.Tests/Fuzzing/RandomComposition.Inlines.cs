// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The inline content and formats of a generated composition.</summary>
internal sealed partial class RandomComposition
{
    /// <summary>The most inlines in a piece of content.</summary>
    private const int MaximumInlines = 5;

    /// <summary>The number of inline makers that nest no further content.</summary>
    private const int LeafInlines = 8;

    /// <summary>The number of form field names per type.</summary>
    private const int FieldNames = 3;

    /// <summary>The deepest a formula nests.</summary>
    private const int MathDepth = 3;

    /// <summary>The number of formula node makers that nest nothing.</summary>
    private const int LeafMathKinds = 2;

    /// <summary>More levels than the typesetter lays out.</summary>
    private const int DeepMath = 70;

    /// <summary>The colours.</summary>
    private static readonly PdfCanvasColor[] Colors =
    [
        PdfCanvasColor.Gray(0.4F), PdfCanvasColor.Rgb(0.8F, 0.2F, 0.1F), PdfCanvasColor.Cmyk(0.1F, 0.6F, 0.2F, 0F),
    ];

    /// <summary>The words text is made from, with the characters line breaking treats specially.</summary>
    private static readonly string[] Words =
    [
        "alpha",
        "beta",
        " ",
        "Words with spaces",
        "Mixed-dash–and—long‐words",
        "soft­hyphen­ated",
        "zero​width",
        "no break space nar fig non‑breaking",
        "join⁠er﻿ and\r",
        "中文字符。「かな」",
        "a中b",
        "tab\there",
        "line\nbreak",
        "antidisestablishmentarianismantidisestablishmentarianismantidisestablishment",
        "UPPER lower MiXeD 123",
        "𝔘𝔫𝔦𝔠𝔬𝔡𝔢",
        "مرحبا",
        string.Empty,
    ];

    /// <summary>The type sizes of runs.</summary>
    private static readonly float[] RunSizes = [6F, 18F, 40F];

    /// <summary>The indents of paragraphs.</summary>
    private static readonly float[] ParagraphIndents = [20F, -5F, 300F];

    /// <summary>The first line indents.</summary>
    private static readonly float[] FirstLineIndents = [14F, -14F];

    /// <summary>The spaces before and after paragraphs.</summary>
    private static readonly float[] ParagraphSpaces = [0F, 12F];

    /// <summary>The line spacings.</summary>
    private static readonly float[] LineSpacings = [1.5F, 1F, 30F];

    /// <summary>The border and padding widths.</summary>
    private static readonly float[] LineWidths = [0.5F, 0F, 6F];

    /// <summary>The tab positions.</summary>
    private static readonly float[] TabPositions = [60F, 10F, 150F, 1000F];

    /// <summary>The sizes of inline images and drawings.</summary>
    private static readonly float[] InlineSides = [10F, 0F, 300F, -1F, 40F];

    /// <summary>The field widths.</summary>
    private static readonly float[] FieldWidths = [80F, 4F, 500F];

    /// <summary>The field heights.</summary>
    private static readonly float[] FieldHeights = [14F, 2F, 60F];

    /// <summary>The field type sizes.</summary>
    private static readonly float[] FieldSizes = [8F, 0F, 20F];

    /// <summary>The hyphenation limits.</summary>
    private static readonly int[] HyphenationLimits = [1, 3, 6];

    /// <summary>The math identifiers, numbers and operators.</summary>
    private static readonly string[] MathTexts = ["x", "sin", string.Empty, "42", "+", "=", "∑"];

    /// <summary>The opening fences.</summary>
    private static readonly string[] Opens = ["(", "[", string.Empty];

    /// <summary>The closing fences.</summary>
    private static readonly string[] Closes = [")", "]", string.Empty];

    /// <summary>Makes each kind of inline, those that nest nothing first.</summary>
    private static readonly Func<RandomComposition, int, PdfInline>[] InlineMakers =
    [
        static (b, _) => new PdfRun(b.MakeText()),
        static (b, _) => b.MakeRun(),
        static (b, _) => b._choices.Flag() ? PdfTab.Instance : PdfLineBreak.Instance,
        static (b, _) => b.MakeField(),
        static (b, _) => b.MakeBookmark(),
        static (b, _) => b.MakeReference(),
        static (b, _) => new PdfMath(b.MakeMathNode(0)) { AlternativeText = b._choices.Uncommon() ? "formula" : null },
        static (b, _) => b.MakeInlineImage(),
        static (b, depth) => new PdfFootnote(b.MakeNoteContent(depth)) { NumberFormat = b.MakeNumberFormat() },
        static (b, depth) => b._choices.Rare() ? PdfEndnote.Of("Short note") : new PdfEndnote(b.MakeNoteContent(depth)) { NumberFormat = b.MakeNumberFormat() },
        static (b, depth) => b.MakeLink(depth),
        static (b, _) => b.MakeInlineGraphic(),
        static (b, _) => b.MakeFormField(),
        static (b, _) => b.MakeFormField(),
    ];

    /// <summary>Makes each kind of formula node, the leaves first.</summary>
    private static readonly Func<RandomComposition, int, PdfMathNode>[] MathMakers =
    [
        static (b, _) => PdfMathText.Identifier(b._choices.Pick(MathTexts)),
        static (b, _) => b._choices.Flag() ? PdfMathText.Number(b._choices.Pick(MathTexts)) : PdfMathText.Operator(b._choices.Pick(MathTexts)),
        static (b, depth) => new PdfMathFraction(b.MakeMathNode(depth + 1), b.MakeMathNode(depth + 1)),
        static (b, depth) => new PdfMathRoot(b.MakeMathNode(depth + 1)) { Index = b._choices.Flag() ? b.MakeMathNode(depth + 1) : null },
        static (b, depth) => new PdfMathScripts(b.MakeMathNode(depth + 1))
        {
            Subscript = b._choices.Flag() ? b.MakeMathNode(depth + 1) : null,
            Superscript = b._choices.Flag() ? b.MakeMathNode(depth + 1) : null,
        },
        static (b, depth) => new PdfMathFenced(b.MakeMathNode(depth + 1)) { Open = b._choices.Pick(Opens), Close = b._choices.Pick(Closes) },
        static (b, depth) => new PdfMathRow([.. Enumerable.Range(0, b._choices.Next(MathDepth)).Select(_ => b.MakeMathNode(depth + 1))]),
    ];

    /// <summary>Makes some inline content.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The inlines.</returns>
    private PdfInline[] MakeInlines(int depth)
    {
        var inlines = new PdfInline[_choices.Next(MaximumInlines + 1)];
        for (var i = 0; i < inlines.Length; i++)
        {
            inlines[i] = InlineMakers[_choices.Next(depth >= Depth ? LeafInlines : InlineMakers.Length)](this, depth);
        }

        return inlines;
    }

    /// <summary>Makes a styled run.</summary>
    /// <returns>The run.</returns>
    private PdfRun MakeRun() => new(MakeText()) { Style = _choices.Uncommon() ? CustomStyle : null, Format = _choices.Flag() ? MakeCharacterFormat() : null };

    /// <summary>Makes the content of a footnote or endnote.</summary>
    /// <param name="depth">How deeply the note is nested.</param>
    /// <returns>The blocks.</returns>
    private List<PdfBlock> MakeNoteContent(int depth)
    {
        var blocks = MakeChildren(depth);
        if (!_choices.Rare())
        {
            blocks.Insert(0, PdfParagraph.Of(MakeText()));
        }

        if (_choices.Rare())
        {
            blocks.Add(MakeLongParagraph());
        }

        return blocks;
    }

    /// <summary>Makes some text.</summary>
    /// <returns>The text.</returns>
    private string MakeText()
    {
        var parts = new string[_choices.Between(1, MaximumInlines)];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = _choices.Pick(Words);
        }

        return string.Join(_choices.Flag() ? " " : string.Empty, parts);
    }

    /// <summary>Makes a field of any kind.</summary>
    /// <returns>The field.</returns>
    private PdfField MakeField() => new(_choices.Pick(
        PdfFieldKind.PageNumber,
        PdfFieldKind.PageCount,
        PdfFieldKind.SectionNumber,
        PdfFieldKind.SectionPageCount,
        PdfFieldKind.Date,
        PdfFieldKind.Title,
        PdfFieldKind.Author,
        PdfFieldKind.PhysicalPageNumber))
    {
        DateFormat = _choices.Uncommon() ? "dd MMM yyyy" : null,
        NumberFormat = _choices.Uncommon() ? MakeNumberFormat() : null,
        Format = _choices.Rare() ? MakeCharacterFormat() : null,
        Style = _choices.Rare() ? CustomStyle : null,
    };

    /// <summary>Makes a bookmark with a new name.</summary>
    /// <returns>The bookmark.</returns>
    private PdfBookmark MakeBookmark()
    {
        _bookmarks++;
        return new($"b{_bookmarks}");
    }

    /// <summary>Gets a name that may or may not exist: a bookmark or a block id.</summary>
    /// <returns>The name.</returns>
    private string MakeTargetName() => _choices.Flag() ? $"b{_choices.Between(1, _bookmarks + 1)}" : $"id{_choices.Between(1, _ids + 1)}";

    /// <summary>Makes a cross-reference.</summary>
    /// <returns>The reference.</returns>
    private PdfCrossReference MakeReference()
    {
        if (_choices.Rare())
        {
            return _choices.Flag() ? PdfCrossReference.ToLabel(MakeTargetName()) : PdfCrossReference.ToPage(MakeTargetName());
        }

        return new(MakeTargetName())
        {
            Display = _choices.Pick(PdfReferenceDisplay.Label, PdfReferenceDisplay.Number, PdfReferenceDisplay.Text, PdfReferenceDisplay.Page),
            IsLink = !_choices.Uncommon(),
            Format = _choices.Rare() ? MakeCharacterFormat() : null,
            Style = _choices.Rare() ? CustomStyle : null,
        };
    }

    /// <summary>Makes a link to a web address, bookmark or page, holding more inline content.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The link.</returns>
    private PdfHyperlink MakeLink(int depth)
    {
        var target = _choices.Pick<Func<RandomComposition, PdfLinkTarget>>(
            static _ => PdfLinkTarget.ToUri("https://example.test/a?b=1"),
            static b => PdfLinkTarget.ToBookmark(b.MakeTargetName()),
            static b => PdfLinkTarget.ToPage(b._choices.Pick(StartNumbers)))(this);
        return new(target, MakeInlines(depth + 1)) { Description = _choices.Flag() ? "A link" : null };
    }

    /// <summary>Makes an image in a line of text.</summary>
    /// <returns>The inline.</returns>
    private PdfInlineImage MakeInlineImage() => new(MakeImage(), _choices.Pick(InlineSides), _choices.Pick(InlineSides))
    {
        Alignment = MakeInlineAlignment(),
        BaselineOffset = _choices.Pick(Spaces),
        AlternativeText = _choices.Flag() ? "icon" : null,
        ActualText = _choices.Uncommon() ? "i" : null,
    };

    /// <summary>Makes a drawing in a line of text.</summary>
    /// <returns>The inline.</returns>
    private PdfInlineGraphic MakeInlineGraphic() => new(MakeComponent(), _choices.Pick(InlineSides), _choices.Pick(InlineSides))
    {
        Alignment = MakeInlineAlignment(),
        BaselineOffset = _choices.Pick(FirstLineIndents),
        AlternativeText = _choices.Flag() ? "graphic" : null,
        ActualText = _choices.Uncommon() ? "g" : null,
    };

    /// <summary>Makes a formula node.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The node.</returns>
    private PdfMathNode MakeMathNode(int depth)
    {
        if (depth == 0 && _choices.Rare() && _choices.Rare())
        {
            return MakeDeepNode();
        }

        // A kind of node the typesetter does not know takes no room.
        if (_choices.Rare() && _choices.Rare())
        {
            return new UnknownMathNode();
        }

        return MathMakers[_choices.Next(depth >= MathDepth ? LeafMathKinds : MathMakers.Length)](this, depth);
    }

    /// <summary>Makes a formula nested past the depth the typesetter lays out.</summary>
    /// <returns>The node.</returns>
    private PdfMathNode MakeDeepNode()
    {
        PdfMathNode node = new UnknownMathNode();
        for (var i = _choices.Next(LeafMathKinds); i < DeepMath; i++)
        {
            node = new PdfMathFenced(node);
        }

        return node;
    }

    /// <summary>Makes an interactive form field; fields that share a name share a type.</summary>
    /// <returns>The field.</returns>
    private PdfFormField MakeFormField()
    {
        var type = _choices.Pick(
            PdfFieldType.Text,
            PdfFieldType.CheckBox,
            PdfFieldType.RadioButton,
            PdfFieldType.ComboBox,
            PdfFieldType.ListBox,
            PdfFieldType.PushButton,
            PdfFieldType.Signature);
        var field = MakeFieldSettings(new(type, $"{type}{_choices.Next(FieldNames)}"));
        if (type == PdfFieldType.Text)
        {
            return MakeTextField(field);
        }

        if (type is PdfFieldType.ComboBox or PdfFieldType.ListBox)
        {
            return field with
            {
                Options = [PdfFieldOption.FromValue("one"), new("two", "Second")],
                Value = _choices.Pick(null, "one", "two"),
            };
        }

        return type is PdfFieldType.PushButton or PdfFieldType.Signature && _choices.Flag() ? field with { Value = "Press" } : field;
    }

    /// <summary>Gives a form field its size, flags and state.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The sized field.</returns>
    private PdfFormField MakeFieldSettings(PdfFormField field) => field with
    {
        Width = _choices.Pick(FieldWidths),
        Height = _choices.Pick(FieldHeights),
        Tooltip = _choices.Flag() ? "Tip" : null,
        Flags = _choices.Uncommon() ? PdfFieldFlags.ReadOnly | PdfFieldFlags.Required : PdfFieldFlags.None,
        FontSize = _choices.Uncommon() ? _choices.Pick(FieldSizes) : null,
        Alignment = MakeInlineAlignment(),
        IsChecked = _choices.Flag(),
        ExportValue = MakeExportValue(field.Type),
    };

    /// <summary>Makes an export value; the buttons of a radio group each need their own.</summary>
    /// <param name="type">The field type.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private string? MakeExportValue(PdfFieldType type)
    {
        if (!_choices.Flag())
        {
            return null;
        }

        _ids++;
        return type == PdfFieldType.RadioButton ? $"Yes{_ids}" : "Yes";
    }

    /// <summary>Gives a text field a value and layout flags that agree with each other.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The field with its text.</returns>
    private PdfFormField MakeTextField(PdfFormField field) =>_choices.Pick<Func<Choices, PdfFormField, PdfFormField>>(
        static (c, f) => f with { Value = c.Pick(null, "text", "a long value that runs past the box it sits in") },
        static (_, f) => f with { Value = "line one\nline two\r\nand a third long line that needs wrapping inside the narrow box", Flags = f.Flags | PdfFieldFlags.Multiline },
        static (_, f) => f with { Value = "secret", Flags = f.Flags | PdfFieldFlags.Password },
        static (c, f) => f with { Value = c.Pick("12", "1234"), MaxLength = MaximumBlocks, Flags = f.Flags | PdfFieldFlags.Comb })(_choices, field);

    /// <summary>Makes a character format with each property set or not.</summary>
    /// <returns>The format.</returns>
    private PdfCharacterFormat MakeCharacterFormat() => new()
    {
        Family = _choices.Rare() ? PdfFontFamily.FromBundled(Creator, PdfBundledFontFamily.Serif) : null,
        Size = _choices.Uncommon() ? _choices.Pick(RunSizes) : null,
        Bold = Maybe(),
        Italic = Maybe(),
        Underline = Maybe(),
        Strikeout = Maybe(),
        Script = _choices.Uncommon() ? _choices.Pick(PdfScript.Normal, PdfScript.Superscript, PdfScript.Subscript) : null,
        SmallCaps = Maybe(),
        AllCaps = _choices.Rare() ? _choices.Flag() : null,
        Color = _choices.Uncommon() ? MakeColor() : null,
        Highlight = _choices.Rare() ? MakeColor() : null,
    };

    /// <summary>Makes a paragraph format with each property set or not.</summary>
    /// <returns>The format.</returns>
    private PdfParagraphFormat MakeParagraphFormat() => MakeBreakingFormat(MakeBoxFormat(MakeSpacingFormat()));

    /// <summary>Makes the alignment, indents and spaces of a paragraph format.</summary>
    /// <returns>The format.</returns>
    private PdfParagraphFormat MakeSpacingFormat() => new()
    {
        Alignment = _choices.Flag() ? MakeAlignment() : null,
        LeftIndent = _choices.Uncommon() ? _choices.Pick(ParagraphIndents) : null,
        RightIndent = _choices.Uncommon() ? _choices.Pick(ParagraphSpaces) : null,
        FirstLineIndent = _choices.Uncommon() ? _choices.Pick(FirstLineIndents) : null,
        SpaceBefore = _choices.Uncommon() ? _choices.Pick(ParagraphSpaces) : null,
        SpaceAfter = _choices.Uncommon() ? _choices.Pick(ParagraphSpaces) : null,
    };

    /// <summary>Adds the line spacing, borders, shading and tab stops.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The fuller format.</returns>
    private PdfParagraphFormat MakeBoxFormat(PdfParagraphFormat format) => format with
    {
        LineSpacing = _choices.Uncommon() ? _choices.Pick(LineSpacings) : null,
        LineSpacingRule = _choices.Uncommon() ? _choices.Pick(PdfLineSpacingRule.Multiple, PdfLineSpacingRule.Exactly, PdfLineSpacingRule.AtLeast) : null,
        Borders = _choices.Uncommon() ? MakeBorders() : null,
        Padding = _choices.Uncommon() ? PdfInsets.Uniform(_choices.Pick(LineWidths)) : null,
        Shading = _choices.Rare() ? MakeColor() : null,
        TabStops = _choices.Uncommon() ? MakeTabStops() : null,
    };

    /// <summary>Adds the keeping, outline, language and hyphenation settings.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The finished format.</returns>
    private PdfParagraphFormat MakeBreakingFormat(PdfParagraphFormat format) => format with
    {
        KeepTogether = Maybe(),
        KeepWithNext = Maybe(),
        PageBreakBefore = _choices.Rare() ? true : null,
        WidowControl = Maybe(),
        OutlineLevel = _choices.Rare() ? _choices.Next(MaximumInlines) : null,
        Language = _choices.Rare() ? _choices.Pick("fr", "de-DE") : null,
        Hyphenate = _choices.Uncommon() ? true : Maybe(),
        HyphenationMinimumWord = _choices.Uncommon() ? _choices.Pick(HyphenationLimits) : null,
        HyphenationMinimumBefore = _choices.Uncommon() ? _choices.Pick(HyphenationLimits) : null,
        HyphenationMinimumAfter = _choices.Uncommon() ? _choices.Pick(HyphenationLimits) : null,
    };

    /// <summary>Makes some tab stops.</summary>
    /// <returns>The stops.</returns>
    private PdfTabStop[] MakeTabStops()
    {
        var stops = new PdfTabStop[_choices.Next(MaximumInlines)];
        for (var i = 0; i < stops.Length; i++)
        {
            stops[i] = new(
                _choices.Pick(TabPositions),
                _choices.Pick(PdfTabAlignment.Left, PdfTabAlignment.Center, PdfTabAlignment.Right, PdfTabAlignment.Decimal),
                _choices.Pick(PdfTabLeader.None, PdfTabLeader.Dots, PdfTabLeader.Dashes, PdfTabLeader.Line));
        }

        return stops;
    }

    /// <summary>Makes a set of borders.</summary>
    /// <returns>The borders.</returns>
    private PdfBorders MakeBorders()
    {
        var side = MakeSide();
        return _choices.Pick(PdfBorders.Box(side), PdfBorders.TopAndBottom(side), new(side, null, side, null));
    }

    /// <summary>Makes a border side.</summary>
    /// <returns>The side.</returns>
    private PdfBorderSide MakeSide() =>
        new(_choices.Pick(LineWidths), MakeColor(), _choices.Pick(PdfLineStyle.Solid, PdfLineStyle.Dashed, PdfLineStyle.Dotted));

    /// <summary>Makes a colour.</summary>
    /// <returns>The colour.</returns>
    private PdfCanvasColor MakeColor() => _choices.Pick(Colors);

    /// <summary>Makes an alignment.</summary>
    /// <returns>The alignment.</returns>
    private PdfTextAlignment MakeAlignment() => _choices.Pick(PdfTextAlignment.Left, PdfTextAlignment.Center, PdfTextAlignment.Right, PdfTextAlignment.Justify);

    /// <summary>Makes an inline alignment.</summary>
    /// <returns>The alignment.</returns>
    private PdfInlineAlignment MakeInlineAlignment() =>
        _choices.Pick(PdfInlineAlignment.Baseline, PdfInlineAlignment.Middle, PdfInlineAlignment.Top, PdfInlineAlignment.Bottom);

    /// <summary>Makes a number format.</summary>
    /// <returns>The format.</returns>
    private PdfNumberFormat MakeNumberFormat() =>
        _choices.Pick(PdfNumberFormat.Decimal, PdfNumberFormat.LowerRoman, PdfNumberFormat.UpperRoman, PdfNumberFormat.LowerAlpha, PdfNumberFormat.UpperAlpha);

    /// <summary>A kind of formula node of a caller's own, which the typesetter does not know.</summary>
    private sealed record UnknownMathNode : PdfMathNode
    {
        /// <inheritdoc/>
        public override string ToLinearText() => "?";
    }
}
