// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Cuts the inlines of a paragraph into measured atoms: words, spaces, tabs, breaks, footnote numbers, marks and inline objects.
/// Words are cut further where a line may break inside them: after hyphens and dashes, at soft hyphens and hyphenation points,
/// at zero width spaces and between ideographs. No-break spaces and word joiners keep words together.
/// </summary>
[DebuggerDisplay("AtomBuilder: {_atoms.Count} atoms")]
internal sealed class AtomBuilder
{
    /// <summary>The middle of lower case letters as a fraction of the font's ascent.</summary>
    private const float LowerCaseMiddle = 0.33F;

    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>What a cross-reference shows while its target is not known.</summary>
    private const string MissingReference = "??";

    /// <summary>A no-break space.</summary>
    private const char NoBreakSpace = '\u00A0';

    /// <summary>A narrow no-break space.</summary>
    private const char NarrowNoBreakSpace = '\u202F';

    /// <summary>A figure space, which does not break.</summary>
    private const char FigureSpace = '\u2007';

    /// <summary>A soft hyphen: a place a word may break, with a hyphen shown only when it does.</summary>
    private const char SoftHyphen = '\u00AD';

    /// <summary>A zero width space: a place a line may break that shows nothing.</summary>
    private const char ZeroWidthSpace = '\u200B';

    /// <summary>A word joiner, which keeps the characters either side together and shows nothing.</summary>
    private const char WordJoiner = '\u2060';

    /// <summary>A zero width no-break space, the old word joiner.</summary>
    private const char ZeroWidthNoBreakSpace = '\uFEFF';

    /// <summary>A non-breaking hyphen.</summary>
    private const char NonBreakingHyphen = '\u2011';

    /// <summary>The characters that must not start a line in Chinese and Japanese text: closing marks and small kana.</summary>
    private const string NoStart = "\u3001\u3002\uFF0C\uFF0E\u30FB\uFF1A\uFF1B\uFF1F\uFF01\u30FC\u2019\u201D\uFF09\u3015\uFF3D\uFF5D\u3009\u300B\u300D\u300F\u3011\u3019\u3017\u301F\u309D\u309E\u30FD\u30FE\u3041\u3043\u3045\u3047\u3049\u3063\u3083\u3085\u3087\u308E\u30A1\u30A3\u30A5\u30A7\u30A9\u30C3\u30E3\u30E5\u30E7\u30EE\u30F5\u30F6\u3005\u303B\u2010\u30A0\u2013\u301C%)]}!?,.:;";

    /// <summary>The characters that must not end a line in Chinese and Japanese text: opening marks.</summary>
    private const string NoEnd = "\u2018\u201C\uFF08\u3014\uFF3B\uFF5B\u3008\u300A\u300C\u300E\u3010\u3018\u3016\u301D([{";

    /// <summary>The ranges of ideographs, kana and full width forms, which are written without spaces between words.</summary>
    private static readonly (char Low, char High)[] IdeographicRanges =
    [
        ('⺀', '⿟'),
        ('　', 'ヿ'),
        ('㐀', '䶿'),
        ('一', '鿿'),
        ('豈', '﫿'),
        ('＀', '￯'),
    ];

    /// <summary>The document, its styles and the values fields and references show.</summary>
    private readonly LayoutEnv _env;

    /// <summary>The values fields show.</summary>
    private readonly FieldContext _fields;

    /// <summary>The atoms made so far.</summary>
    private readonly List<Atom> _atoms = [];

    /// <summary>The text of the word being collected.</summary>
    private readonly StringBuilder _word = new();

    /// <summary>The link the text being added is part of, or <see langword="null"/>.</summary>
    private PdfHyperlink? _link;

    /// <summary>Whether the last atom made was a word, so the next word with no space before it joins it.</summary>
    private bool _lastWasWord;

    /// <summary>The last character added to the word, for the rules of breaking between ideographs.</summary>
    private char _previous;

    /// <summary>Whether the hyphenator threw, so it is not asked again for this paragraph.</summary>
    private bool _hyphenatorFailed;

    /// <summary>Initializes a new instance of the <see cref="AtomBuilder"/> class.</summary>
    /// <param name="env">The document, its styles and the values fields and references show.</param>
    internal AtomBuilder(LayoutEnv env)
    {
        _env = env;
        _fields = env.Fields;
    }

    /// <summary>Gets the footnotes met while building, in order.</summary>
    internal List<NoteRef> Notes { get; } = [];

    /// <summary>Gets or sets the paragraph formatting, whose language and hyphenation settings apply.</summary>
    internal ResolvedParagraph? Paragraph { get; set; }

    /// <summary>Gets the styles.</summary>
    private PdfStyleSheet Styles => _env.Styles;

    /// <summary>Cuts inlines into atoms.</summary>
    /// <param name="inlines">The inlines.</param>
    /// <param name="format">The character formatting of the paragraph.</param>
    /// <returns>The atoms.</returns>
    internal List<Atom> Build(IReadOnlyList<PdfInline> inlines, ResolvedCharacter format)
    {
        foreach (var inline in inlines)
        {
            AddInline(inline, format);
        }

        return _atoms;
    }

    /// <summary>Determines whether a character is written without spaces between words, so a line may break before or after it.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for ideographs, kana and full width forms.</returns>
    private static bool IsIdeographic(char character)
    {
        foreach (var (low, high) in IdeographicRanges)
        {
            if (character >= low && character <= high)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether a line may break between two characters with no space between them.</summary>
    /// <param name="before">The character before.</param>
    /// <param name="after">The character after.</param>
    /// <returns><see langword="true"/> when a break is allowed.</returns>
    private static bool CanBreakBetween(char before, char after) =>
        (IsIdeographic(before) || IsIdeographic(after))
        && !NoStart.Contains(after, StringComparison.Ordinal)
        && !NoEnd.Contains(before, StringComparison.Ordinal)
        && !(char.IsAsciiLetterOrDigit(before) && char.IsAsciiLetterOrDigit(after));

    /// <summary>Determines whether a line may break after a hyphen or dash in a word.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for a hyphen, en dash or em dash.</returns>
    private static bool IsBreakingDash(char character) => character is '-' or '\u2010' or '\u2013' or '\u2014';

    /// <summary>Determines whether a character shows nothing and keeps the characters either side together.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for a carriage return, word joiner or zero width no-break space.</returns>
    private static bool IsInvisibleJoiner(char character) => character is '\r' or WordJoiner or ZeroWidthNoBreakSpace;

    /// <summary>Determines whether a character is a space or hyphen that no line breaks at.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for no-break spaces and the non-breaking hyphen.</returns>
    private static bool IsNoBreak(char character) => character is NoBreakSpace or NarrowNoBreakSpace or FigureSpace or NonBreakingHyphen;

    /// <summary>Gets what a cross-reference shows of its target.</summary>
    /// <param name="display">What the reference shows.</param>
    /// <param name="target">The target as the pass before found it.</param>
    /// <returns>The text.</returns>
    private static string GetReferenceText(PdfReferenceDisplay display, TargetInfo target) => display switch
    {
        PdfReferenceDisplay.Number => target.Number ?? target.PageLabel,
        PdfReferenceDisplay.Text => target.Text ?? target.Label ?? target.PageLabel,
        PdfReferenceDisplay.Page => target.PageLabel,
        _ => target.Label ?? target.Text ?? target.PageLabel,
    };

    /// <summary>Makes the structure node of an image or graphic in the text, or none when it is decoration.</summary>
    /// <param name="type">The structure type.</param>
    /// <param name="parent">The paragraph's or link's node.</param>
    /// <param name="alternative">The alternative text, or <see langword="null"/> for decoration.</param>
    /// <param name="actual">The text it stands for, or <see langword="null"/>.</param>
    /// <returns>The node, or <see langword="null"/>.</returns>
    private static StructNode? CreateObjectNode(string type, StructNode? parent, string? alternative, string? actual) =>
        parent is null || alternative is null ? null : new StructNode(type, parent, PdfTagOptions.Default with { AlternativeText = alternative, ActualText = actual });

    /// <summary>Determines whether a word is long enough and made only of letters, so it may be hyphenated.</summary>
    /// <param name="word">The word.</param>
    /// <param name="paragraph">The paragraph formatting.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    private static bool IsHyphenatable(string word, ResolvedParagraph paragraph)
    {
        if (word.Length < paragraph.HyphenationMinimumWord)
        {
            return false;
        }

        foreach (var character in word)
        {
            if (!char.IsLetter(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds one inline.</summary>
    /// <param name="inline">The inline.</param>
    /// <param name="format">The formatting it inherits.</param>
    /// <exception cref="ArgumentException">The inline is not one of the library's.</exception>
    private void AddInline(PdfInline inline, ResolvedCharacter format)
    {
        if (!TryAddText(inline, format) && !TryAddMark(inline, format) && !TryAddObject(inline, format))
        {
            throw new ArgumentException($"The inline '{inline}' is not supported.", nameof(inline));
        }
    }

    /// <summary>Adds an inline that shows text: a run, a field, a link or a cross-reference.</summary>
    /// <param name="inline">The inline.</param>
    /// <param name="format">The formatting it inherits.</param>
    /// <returns><see langword="true"/> when the inline was one of these.</returns>
    private bool TryAddText(PdfInline inline, ResolvedCharacter format)
    {
        switch (inline)
        {
            case PdfRun run:
            {
                AddText(run.Text, Styles.ApplyCharacterStyle(format, run.Style).Apply(run.Format));
                return true;
            }

            case PdfField field:
            {
                AddText(_fields.GetText(field), Styles.ApplyCharacterStyle(format, field.Style).Apply(field.Format));
                return true;
            }

            case PdfHyperlink link:
            {
                AddLink(link, format);
                return true;
            }

            case PdfCrossReference reference:
            {
                AddReference(reference, format);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Adds an inline that marks a place: a footnote, an endnote, a bookmark, a tab or a line break.</summary>
    /// <param name="inline">The inline.</param>
    /// <param name="format">The formatting it inherits.</param>
    /// <returns><see langword="true"/> when the inline was one of these.</returns>
    private bool TryAddMark(PdfInline inline, ResolvedCharacter format)
    {
        switch (inline)
        {
            case PdfFootnote footnote:
            {
                AddNote(footnote, format);
                return true;
            }

            case PdfEndnote endnote:
            {
                AddEndnote(endnote, format);
                return true;
            }

            case PdfBookmark bookmark:
            {
                AddMark(bookmark, format);
                return true;
            }

            case PdfTab or PdfLineBreak:
            {
                AddPlain(inline is PdfTab ? AtomKind.Tab : AtomKind.Break, format);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Adds an inline object: an image, a graphic, a formula or a form control.</summary>
    /// <param name="inline">The inline.</param>
    /// <param name="format">The formatting it inherits.</param>
    /// <returns><see langword="true"/> when the inline was one of these.</returns>
    private bool TryAddObject(PdfInline inline, ResolvedCharacter format)
    {
        switch (inline)
        {
            case PdfInlineImage image:
            {
                AddImage(image, format);
                return true;
            }

            case PdfInlineGraphic graphic:
            {
                AddGraphic(graphic, format);
                return true;
            }

            case PdfMath math:
            {
                AddMath(math, format);
                return true;
            }

            case PdfFormField field:
            {
                AddFormField(field, format);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Adds the inlines of a link, in the hyperlink style unless they carry their own formatting.</summary>
    /// <param name="link">The link.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddLink(PdfHyperlink link, ResolvedCharacter format)
    {
        FlushWord(format);
        var outer = _link;
        _link = link;
        var linked = Styles.Contains(PdfStyleNames.Hyperlink) ? Styles.ApplyCharacterStyle(format, PdfStyleNames.Hyperlink) : format;
        foreach (var inline in link.Content)
        {
            AddInline(inline, linked);
        }

        FlushWord(linked);
        _link = outer;
    }

    /// <summary>Adds a footnote's number.</summary>
    /// <param name="footnote">The footnote.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddNote(PdfFootnote footnote, ResolvedCharacter format)
    {
        FlushWord(format);
        var number = _env.Notes.Next();
        var label = NumberText.Format(number, footnote.NumberFormat);
        var noteFormat = Styles.Contains(PdfStyleNames.FootnoteReference) ? Styles.ApplyCharacterStyle(format, PdfStyleNames.FootnoteReference) : format;
        var atom = new Atom(AtomKind.Note, label, noteFormat) { NoteIndex = Notes.Count, JoinsPrevious = _lastWasWord };
        Notes.Add(new(footnote, number, label));
        Add(atom);
        _lastWasWord = true;
    }

    /// <summary>Adds an endnote's number, linked to the note, and queues the note for the next endnote list.</summary>
    /// <param name="endnote">The endnote.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddEndnote(PdfEndnote endnote, ResolvedCharacter format)
    {
        FlushWord(format);
        _env.EndnoteNumber++;
        _env.EndnoteSequence++;
        var label = NumberText.Format(_env.EndnoteNumber, endnote.NumberFormat);
        var reference = $"__endref{_env.EndnoteSequence}";
        var note = $"__endnote{_env.EndnoteSequence}";
        _env.Endnotes.Add(new(endnote, label, reference, note));
        var noteFormat = Styles.Contains(PdfStyleNames.FootnoteReference) ? Styles.ApplyCharacterStyle(format, PdfStyleNames.FootnoteReference) : format;
        Add(new(AtomKind.Mark, string.Empty, format) { Bookmark = reference, JoinsPrevious = _lastWasWord });
        var outer = _link;
        _link = new(PdfLinkTarget.ToBookmark(note), []) { Description = $"Endnote {label}" };
        Add(new(AtomKind.Note, label, noteFormat) { JoinsPrevious = true });
        _link = outer;
        _lastWasWord = true;
    }

    /// <summary>Adds the text of a cross-reference: its target's label, number, text or page as the pass before found it.</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddReference(PdfCrossReference reference, ResolvedCharacter format)
    {
        var target = _env.FindTarget(reference.Target);
        if (target is null && _env.Shared.Previous is not null)
        {
            var message = $"A cross-reference names '{reference.Target}', which no block, caption or bookmark has.";
            _env.Report(PdfComposeIssue.MissingTarget, PdfComposeSeverity.Error, message, reference.Target, 0);
        }

        var text = target is null ? MissingReference : GetReferenceText(reference.Display, target);
        var styled = Styles.ApplyCharacterStyle(format, reference.Style).Apply(reference.Format);
        if (!reference.IsLink || target is null)
        {
            AddText(text, styled);
            return;
        }

        FlushWord(format);
        var outer = _link;
        _link = new(PdfLinkTarget.ToBookmark(reference.Target), []) { Description = text };
        AddText(text, styled);
        _link = outer;
    }

    /// <summary>Adds a bookmark's place.</summary>
    /// <param name="bookmark">The bookmark.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddMark(PdfBookmark bookmark, ResolvedCharacter format)
    {
        FlushWord(format);
        Add(new(AtomKind.Mark, string.Empty, format) { Bookmark = bookmark.Name, JoinsPrevious = _lastWasWord });
    }

    /// <summary>Adds a tab or a line break.</summary>
    /// <param name="kind">The kind of atom.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddPlain(AtomKind kind, ResolvedCharacter format)
    {
        FlushWord(format);
        Add(new(kind, string.Empty, format));
        _lastWasWord = false;
    }

    /// <summary>Adds an image in the text.</summary>
    /// <param name="image">The image.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddImage(PdfInlineImage image, ResolvedCharacter format)
    {
        var width = image.Width;
        var height = image.Height;
        AddObject(format, width, height, image.Alignment, image.BaselineOffset, (parent, artifact) =>
        {
            var node = CreateObjectNode("Figure", parent, image.AlternativeText, image.ActualText);
            return [new ImageCommand(node, node is null ? artifact : PdfArtifactKind.Layout, image.Image, new(0F, 0F, width, height))];
        });
    }

    /// <summary>Adds a vector graphic in the text.</summary>
    /// <param name="graphic">The graphic.</param>
    /// <param name="format">The formatting it inherits.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddGraphic(PdfInlineGraphic graphic, ResolvedCharacter format) =>
        AddObject(format, graphic.Width, graphic.Height, graphic.Alignment, graphic.BaselineOffset, (parent, artifact) => DrawGraphic(graphic, parent, artifact));

    /// <summary>Draws a vector graphic in the text.</summary>
    /// <param name="graphic">The graphic.</param>
    /// <param name="parent">The paragraph's or link's node.</param>
    /// <param name="artifact">The kind of artifact when it has no node.</param>
    /// <returns>What it drew; nothing when its component threw.</returns>
    private List<DrawCommand> DrawGraphic(PdfInlineGraphic graphic, StructNode? parent, PdfArtifactKind artifact)
    {
        var node = CreateObjectNode("Figure", parent, graphic.AlternativeText, graphic.ActualText);
        var canvas = new PdfComponentCanvas(graphic.Width, graphic.Height, Styles, node, node is null ? artifact : PdfArtifactKind.Layout);
        try
        {
            graphic.Component.Draw(canvas);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _env.Report(PdfComposeIssue.ComponentFailed, PdfComposeSeverity.Error, $"An inline graphic threw while it was drawn: {exception.Message}");
            return [];
        }

        return canvas.Commands;
    }

    /// <summary>Adds a formula in the text.</summary>
    /// <param name="math">The formula.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddMath(PdfMath math, ResolvedCharacter format)
    {
        FlushWord(format);
        var box = MathLayout.Lay(math.Content, format);
        var atom = new Atom(AtomKind.Object, string.Empty, format) { JoinsPrevious = _lastWasWord };
        AtomMetrics.Measure(atom);
        atom.Width = box.Width;
        atom.Ascent = box.Ascent;
        atom.Descent = box.Descent;
        var alternative = math.AlternativeText ?? math.GetText();
        atom.Drawing = (parent, artifact) =>
        {
            var node = parent is null ? null : new StructNode("Formula", parent, PdfTagOptions.Default with { AlternativeText = alternative });
            return box.Render(node, node is null ? artifact : PdfArtifactKind.Layout);
        };
        AddObjectAtom(atom);
    }

    /// <summary>Adds a form control in the text.</summary>
    /// <param name="field">The control.</param>
    /// <param name="format">The formatting it inherits.</param>
    private void AddFormField(PdfFormField field, ResolvedCharacter format)
    {
        var mode = _env.Options.FormControls;
        AddObject(format, field.Width, field.Height, field.Alignment, 0F, (parent, artifact) =>
        {
            var box = new PdfCanvasBox(0F, 0F, field.Width, field.Height);
            return mode == PdfFormControlMode.PrintOnly
                ? FormFieldDrawing.Print(field, box, format, parent, artifact)
                : [new FormWidgetCommand(field, box)];
        });
    }

    /// <summary>Adds an object of a fixed size, placed against the text by its alignment.</summary>
    /// <param name="format">The formatting of the text round it.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="alignment">How it sits against the text.</param>
    /// <param name="offset">How far it is raised from where its alignment puts it.</param>
    /// <param name="draw">Draws it, with its bottom left corner at the origin.</param>
    private void AddObject(ResolvedCharacter format, float width, float height, PdfInlineAlignment alignment, float offset, Func<StructNode?, PdfArtifactKind, List<DrawCommand>> draw)
    {
        FlushWord(format);
        var atom = new Atom(AtomKind.Object, string.Empty, format) { JoinsPrevious = _lastWasWord };
        AtomMetrics.Measure(atom);
        var font = atom.Font!;
        var ascent = font.GetAscent(atom.Size);
        var descent = MathF.Abs(font.GetDescent(atom.Size));
        var bottom = alignment switch
        {
            PdfInlineAlignment.Middle => (ascent * LowerCaseMiddle) - (height * Half),
            PdfInlineAlignment.Top => ascent - height,
            PdfInlineAlignment.Bottom => -descent,
            _ => 0F,
        } + offset;
        atom.Width = MathF.Max(0F, width);
        atom.Ascent = MathF.Max(0F, bottom + height);
        atom.Descent = MathF.Max(0F, -bottom);
        atom.Drawing = (parent, artifact) =>
        {
            var commands = draw(parent, artifact);
            for (var i = 0; i < commands.Count; i++)
            {
                commands[i] = commands[i].Offset(0F, bottom);
            }

            return commands;
        };
        AddObjectAtom(atom);
    }

    /// <summary>Adds an object atom with the current link.</summary>
    /// <param name="atom">The atom, already measured.</param>
    private void AddObjectAtom(Atom atom)
    {
        atom.Link = _link?.Target;
        atom.LinkDescription = _link?.Description;
        _atoms.Add(atom);
        _lastWasWord = true;
        _previous = 'x';
    }

    /// <summary>Adds text, cutting it into words and spaces.</summary>
    /// <param name="text">The text.</param>
    /// <param name="format">The formatting.</param>
    private void AddText(string text, ResolvedCharacter format)
    {
        foreach (var character in text)
        {
            switch (character)
            {
                case ' ':
                {
                    FlushWord(format);
                    Add(new(AtomKind.Space, " ", format));
                    _lastWasWord = false;
                    break;
                }

                case '\t':
                {
                    AddPlain(AtomKind.Tab, format);
                    break;
                }

                case '\n':
                {
                    AddPlain(AtomKind.Break, format);
                    break;
                }

                default:
                {
                    AddWordCharacter(character, format);
                    break;
                }
            }
        }

        FlushWord(format);
    }

    /// <summary>Adds a character that is part of a word, or a character that only changes where a line may break.</summary>
    /// <param name="character">The character.</param>
    /// <param name="format">The formatting.</param>
    private void AddWordCharacter(char character, ResolvedCharacter format)
    {
        if (IsInvisibleJoiner(character))
        {
            return;
        }

        if (character is ZeroWidthSpace or SoftHyphen)
        {
            FlushWord(format);
            MarkBreak(hyphen: character == SoftHyphen);
            _lastWasWord = character == SoftHyphen;
            return;
        }

        if (IsNoBreak(character))
        {
            // Drawn as an ordinary space or hyphen, which every font has, inside the word so no line breaks there.
            AppendCharacter(character == NonBreakingHyphen ? '-' : ' ', format);
            return;
        }

        AppendCharacter(character, format);
        if (!IsBreakingDash(character) || _word.Length <= 1)
        {
            return;
        }

        FlushWord(format);
        MarkBreak(hyphen: false);
    }

    /// <summary>Adds a character to the word, first ending the word when a line may break before the character.</summary>
    /// <param name="character">The character.</param>
    /// <param name="format">The formatting.</param>
    private void AppendCharacter(char character, ResolvedCharacter format)
    {
        if (_previous != '\0' && (_word.Length > 0 || _lastWasWord) && CanBreakBetween(_previous, character))
        {
            FlushWord(format);
            MarkBreak(hyphen: false);
        }

        _ = _word.Append(character);
        _previous = character;
    }

    /// <summary>Marks a place a line may break after the last atom, which the next atom still joins.</summary>
    /// <param name="hyphen">Whether a hyphen is shown when the line breaks there.</param>
    private void MarkBreak(bool hyphen)
    {
        if (_atoms.Count == 0 || _atoms[^1].Kind is not (AtomKind.Word or AtomKind.Object or AtomKind.Note))
        {
            return;
        }

        _atoms[^1].BreakAfter = true;
        _atoms[^1].HyphenAfter |= hyphen;
    }

    /// <summary>Makes atoms of the word collected so far.</summary>
    /// <param name="format">The formatting of the word.</param>
    private void FlushWord(ResolvedCharacter format)
    {
        if (_word.Length == 0)
        {
            return;
        }

        var text = _word.ToString();
        _ = _word.Clear();
        if (format.AllCaps)
        {
            text = text.ToUpperInvariant();
        }

        if (format.SmallCaps && !format.AllCaps)
        {
            AddSmallCapitals(text, format);
        }
        else
        {
            AddWord(text, format);
        }

        _lastWasWord = true;
    }

    /// <summary>Adds a word, cut at the places the hyphenator allows when the paragraph is hyphenated.</summary>
    /// <param name="text">The word.</param>
    /// <param name="format">The formatting.</param>
    private void AddWord(string text, ResolvedCharacter format)
    {
        var breaks = FindHyphenation(text);
        if (breaks.Count == 0)
        {
            Add(new(AtomKind.Word, text, format) { JoinsPrevious = _lastWasWord });
            return;
        }

        var start = 0;
        var joins = _lastWasWord;
        foreach (var point in breaks)
        {
            Add(new(AtomKind.Word, text[start..point], format) { JoinsPrevious = joins, BreakAfter = true, HyphenAfter = true });
            joins = true;
            start = point;
        }

        Add(new(AtomKind.Word, text[start..], format) { JoinsPrevious = true });
    }

    /// <summary>Asks the hyphenator where a word may break, keeping the places that leave enough letters either side.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The places, in increasing order, as offsets into the word.</returns>
    private List<int> FindHyphenation(string word)
    {
        List<int> found = [];
        if (Paragraph is not { Hyphenate: true } paragraph || _env.Options.Hyphenator is not { } hyphenator || _hyphenatorFailed || !IsHyphenatable(word, paragraph))
        {
            return found;
        }

        IReadOnlyList<int> points;
        try
        {
            points = hyphenator.FindBreaks(word, paragraph.Language);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _hyphenatorFailed = true;
            var message = $"The hyphenator threw for the word '{word}', so the paragraph is not hyphenated: {exception.Message}";
            _env.Report(PdfComposeIssue.ComponentFailed, PdfComposeSeverity.Warning, message);
            return found;
        }

        var last = 0;
        foreach (var point in points)
        {
            if (point <= last || point < paragraph.HyphenationMinimumBefore || word.Length - point < paragraph.HyphenationMinimumAfter || char.IsLowSurrogate(word[point]))
            {
                continue;
            }

            found.Add(point);
            last = point;
        }

        return found;
    }

    /// <summary>Adds a word with its lower case letters as smaller capitals, in as few atoms as it takes.</summary>
    /// <param name="text">The word.</param>
    /// <param name="format">The formatting.</param>
    private void AddSmallCapitals(string text, ResolvedCharacter format)
    {
        var start = 0;
        var joins = _lastWasWord;
        while (start < text.Length)
        {
            var small = char.IsLower(text[start]);
            var end = start + 1;
            while (end < text.Length && char.IsLower(text[end]) == small)
            {
                end++;
            }

            var piece = text[start..end];
            Add(new(AtomKind.Word, small ? piece.ToUpperInvariant() : piece, format) { IsSmallCapital = small, JoinsPrevious = joins });
            joins = true;
            start = end;
        }
    }

    /// <summary>Measures an atom, gives it the current link and adds it.</summary>
    /// <param name="atom">The atom.</param>
    private void Add(Atom atom)
    {
        atom.Link = _link?.Target;
        atom.LinkDescription = _link?.Description;
        AtomMetrics.Measure(atom);
        _atoms.Add(atom);

        // Only a word carries on the run of characters that the rules for breaking between ideographs look at.
        _previous = atom.Kind == AtomKind.Word ? _previous : '\0';
    }
}
