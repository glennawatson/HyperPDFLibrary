// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Calls a document creator from a tape of choices: fonts, pictures of every kind, shadings, patterns, tags, imported
/// pages, document parts and every drawing call of a page. A call the creator refuses is left out.
/// </summary>
internal sealed partial class RandomCreator
{
    /// <summary>The most calls on the creator.</summary>
    private const int MaximumCalls = 8;

    /// <summary>The most drawing calls on a page.</summary>
    private const int MaximumDrawing = 14;

    /// <summary>The number of colours.</summary>
    private const int Colors = 0x1000000;

    /// <summary>Numbers to draw with, mostly usable.</summary>
    private static readonly float[] Numbers = [10F, 1F, 40F, 100F, 0F, 250F];

    /// <summary>Numbers that are refused or make odd shapes.</summary>
    private static readonly float[] Odd = [-1F, float.NaN, float.PositiveInfinity, -720F, 100_000F];

    /// <summary>Text to draw.</summary>
    private static readonly string[] Texts =
    [
        "Words that are long enough to wrap inside a narrow box of text", "Short", string.Empty, "two\nlines", "café α 中 😀", "a",
    ];

    /// <summary>MIME types of attached files, some of them not valid.</summary>
    private static readonly string?[] MimeTypes = [null, "text/plain", "application/vnd.ms-excel", "text", "/plain", "text/", "text/plain/x", "text/pl ain"];

    /// <summary>The decisions.</summary>
    private readonly Choices _choices;

    /// <summary>The document being written.</summary>
    private readonly PdfDocumentCreator _creator;

    /// <summary>A document whose pages are copied in.</summary>
    private readonly PdfDocument _source;

    /// <summary>Cancels encoding.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The fonts made so far.</summary>
    private readonly List<PdfCanvasFont> _fonts = [];

    /// <summary>The pictures made so far.</summary>
    private readonly List<PdfCreatedImage> _images = [];

    /// <summary>The shadings and patterns made so far.</summary>
    private readonly List<PdfObjectId> _shadings = [];

    /// <summary>The tiling and shading patterns made so far.</summary>
    private readonly List<PdfObjectId> _patterns = [];

    /// <summary>The pages imported as forms so far.</summary>
    private readonly List<PdfImportedPage> _forms = [];

    /// <summary>The colour spaces made so far.</summary>
    private readonly List<PdfIccColorSpace> _colorSpaces = [];

    /// <summary>The structure elements made so far.</summary>
    private readonly List<PdfTagElement> _elements = [];

    /// <summary>Initializes a new instance of the <see cref="RandomCreator"/> class.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="creator">The document being written.</param>
    /// <param name="source">A document whose pages are copied in.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal RandomCreator(Choices choices, PdfDocumentCreator creator, PdfDocument source, CancellationToken cancellationToken)
    {
        _choices = choices;
        _creator = creator;
        _source = source;
        _cancellationToken = cancellationToken;
        _fonts.Add(creator.EmbedBundledFont(PdfBundledFontFamily.Sans, false, false));
    }

    /// <summary>The calls on the creator.</summary>
    private enum Call
    {
        /// <summary>Draws a page.</summary>
        Page = 0,

        /// <summary>Adds a font.</summary>
        Font = 1,

        /// <summary>Adds a picture.</summary>
        Image = 2,

        /// <summary>Adds a shading or pattern.</summary>
        Shading = 3,

        /// <summary>Adds a structure element.</summary>
        Tag = 4,

        /// <summary>Imports a page.</summary>
        Import = 5,

        /// <summary>Attaches a file or sets the document parts.</summary>
        Other = 6,
    }

    /// <summary>The ways of adding a font.</summary>
    private enum FontCall
    {
        /// <summary>A bundled face.</summary>
        Bundled = 0,

        /// <summary>The default fallbacks.</summary>
        Fallbacks = 1,

        /// <summary>A face with the default fallbacks.</summary>
        WithFallbacks = 2,

        /// <summary>The faces of flow options.</summary>
        Flow = 3,

        /// <summary>Flow options from font sources.</summary>
        Sources = 4,

        /// <summary>A face with embedding options.</summary>
        Options = 5,

        /// <summary>A standard face that is not embedded.</summary>
        BuiltIn = 6,
    }

    /// <summary>The calls that do not draw or make a resource.</summary>
    private enum Extra
    {
        /// <summary>Attaches a file.</summary>
        Attachment = 0,

        /// <summary>Sets the document parts.</summary>
        Parts = 1,

        /// <summary>Moves the pages of a part hierarchy.</summary>
        Remap = 2,

        /// <summary>Lays out blocks on new pages.</summary>
        Flow = 3,

        /// <summary>Builds a structure tree of its own.</summary>
        Tags = 4,

        /// <summary>Draws a form.</summary>
        Form = 5,
    }

    /// <summary>Gets a value indicating whether a page object was overwritten, so the document cannot be read back in full.</summary>
    internal bool Damaged { get; private set; }

    /// <summary>Makes the options of a creator.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The options.</returns>
    internal static PdfDocumentCreatorOptions MakeOptions(Choices choices) => new()
    {
        Tagged = choices.Flag(),
        Title = choices.Rare() ? string.Empty : Maybe(choices, "Title"),
        Author = Maybe(choices, "Author"),
        Subject = Maybe(choices, "Subject"),
        Keywords = Maybe(choices, "one, two"),
        CreatorTool = Maybe(choices, "Tool"),
        Producer = choices.Uncommon() ? string.Empty : "Producer",
        Language = Maybe(choices, "en-AU"),
        UaClaim = (PdfUaConformance)choices.Next((int)PdfUaConformance.Part2 + 1),
        UseDefaultFallbackFonts = choices.Flag(),
        CustomInfo = choices.Uncommon() ? new Dictionary<string, string>(StringComparer.Ordinal) { ["Source"] = choices.Flag() ? "tape" : string.Empty } : null,
        Clock = choices.Flag() ? new RandomComposition.FuzzClock() : null,
    };

    /// <summary>Makes calls on the creator.</summary>
    /// <returns>The task.</returns>
    internal async Task RunAsync()
    {
        var calls = _choices.Between(1, MaximumCalls);
        for (var i = 0; i < calls; i++)
        {
            try
            {
                await CallAsync();
            }
            catch (ArgumentException)
            {
                // The creator refused the values; the document must still be writable.
            }
            catch (InvalidOperationException)
            {
                // The call does not suit the document, such as tags on an untagged one.
            }
            catch (NotSupportedException)
            {
                // A picture file of a kind the creator does not read.
            }
            catch (InvalidDataException)
            {
                // A picture file that is damaged.
            }
        }

        DividePages();
    }

    /// <summary>Gives a piece of text or leaves it out.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="text">The text.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Maybe(Choices choices, string text) => choices.Flag() ? text : null;

    /// <summary>Divides the pages there are into parts, or leaves whatever was set.</summary>
    private void DividePages()
    {
        var pages = _creator.PageCount;
        if (pages == 0 || _choices.Flag())
        {
            return;
        }

        var first = _choices.Next(pages);
        var rest = first + 1 < pages ? PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(first + 1, pages - 1)) : null;
        var lead = PdfDocumentPartItem.Leaf(0, first) with { Metadata = new Dictionary<string, string>(StringComparer.Ordinal) { ["Record"] = Text() } };
        _creator.SetDocumentParts(new(rest is null ? PdfDocumentPartItem.Of(lead) : PdfDocumentPartItem.Of(lead, rest)));
    }

    /// <summary>Makes one call.</summary>
    /// <returns>The task.</returns>
    private async Task CallAsync()
    {
        switch ((Call)_choices.Next((int)Call.Other + 1))
        {
            case Call.Font:
                {
                    AddFont();
                    break;
                }

            case Call.Image:
                {
                    await AddImageAsync();
                    break;
                }

            case Call.Shading:
                {
                    AddShading();
                    break;
                }

            case Call.Tag:
                {
                    AddElement();
                    break;
                }

            case Call.Import:
                {
                    await ImportAsync();
                    break;
                }

            case Call.Page:
                {
                    DrawPage();
                    break;
                }

            default:
                {
                    Describe();
                    break;
                }
        }
    }

    /// <summary>Attaches a file, sets the document parts, lays out a flow, tags on the side or draws a form.</summary>
    private void Describe()
    {
        switch ((Extra)_choices.Next((int)Extra.Form + 1))
        {
            case Extra.Attachment:
                {
                    AddAttachment();
                    break;
                }

            case Extra.Parts:
                {
                    _creator.SetDocumentParts(_choices.Flag() ? new(_choices.Rare() ? MakeDeepPart() : MakePart(0)) : null);
                    break;
                }

            case Extra.Remap:
                {
                    RemapParts();
                    break;
                }

            case Extra.Flow:
                {
                    _ = _creator.AddFlow(_choices.Flag() ? [] : [new PdfFlowHeading(1, "Title"), new PdfFlowParagraph(Text())], _cancellationToken);
                    break;
                }

            case Extra.Tags:
                {
                    TagAside();
                    break;
                }

            default:
                {
                    DrawForm();
                    break;
                }
        }
    }

    /// <summary>Makes a part with more levels than a hierarchy may have.</summary>
    /// <returns>The part.</returns>
    private PdfDocumentPartItem MakeDeepPart()
    {
        var part = PdfDocumentPartItem.Leaf(0, _choices.Next(MaximumCalls));
        for (var i = 0; i <= PdfLimits.MaxNesting; i++)
        {
            part = PdfDocumentPartItem.Of(part);
        }

        return part;
    }

    /// <summary>Maps a part hierarchy through pages that moved or were removed.</summary>
    private void RemapParts()
    {
        var map = new int[_choices.Next(MaximumCalls + MaximumCalls)];
        for (var i = 0; i < map.Length; i++)
        {
            map[i] = _choices.Next(MaximumCalls) - 1;
        }

        if (new PdfDocumentPartTree(MakePart(0)).Remap(map) is { } remapped)
        {
            _creator.SetDocumentParts(remapped);
        }
    }

    /// <summary>Builds and finishes a structure tree apart from the document's, then tries to change it.</summary>
    private void TagAside()
    {
        var tags = _choices.Flag() ? new PdfTagTree(_creator.Sink) : new PdfTagTree(_creator.Sink, true);
        _ = tags.AddElement(tags.Root, _choices.Pick(Types), MakeTagOptions());
        _ = tags.Finish();
        _ = tags.Finish();
        _ = tags.AddElement(tags.Root, "P");
    }

    /// <summary>Draws a form XObject, now and then finishing it twice.</summary>
    private void DrawForm()
    {
        var canvas = _creator.BeginForm(_creator.Sink.Reserve(), MaximumCalls, MaximumCalls);
        try
        {
            Draw(ref canvas);
            canvas.FinishAsForm();
            if (_choices.Rare())
            {
                canvas.FinishAsForm();
            }
        }
        finally
        {
            canvas.Dispose();
        }
    }

    /// <summary>Picks a number to draw with, now and then an unusable one.</summary>
    /// <returns>The number.</returns>
    private float Number() => _choices.Rare() && _choices.Rare() ? _choices.Pick(Odd) : _choices.Pick(Numbers);

    /// <summary>Picks text.</summary>
    /// <returns>The text.</returns>
    private string Text() => _choices.Pick(Texts);

    /// <summary>Picks a font made so far.</summary>
    /// <returns>The font.</returns>
    private PdfCanvasFont Font() => _fonts[_choices.Next(_fonts.Count)];

    /// <summary>Picks a colour.</summary>
    /// <returns>The colour.</returns>
    private PdfRgbColor Color() => PdfRgbColor.FromRgb24((uint)_choices.Next(Colors));

    /// <summary>Adds a font.</summary>
    private void AddFont()
    {
        var family = (PdfBundledFontFamily)_choices.Next((int)PdfBundledFontFamily.Emoji + 1);
        switch (_choices.Next((int)FontCall.BuiltIn + 1))
        {
            case (int)FontCall.BuiltIn:
                {
                    _fonts.Add(_creator.AddBuiltInFont((AppearanceFont)_choices.Next((int)AppearanceFont.CourierBoldOblique + 1)));
                    break;
                }

            case (int)FontCall.Fallbacks:
                {
                    _fonts.AddRange(_creator.EmbedDefaultFallbacks());
                    break;
                }

            case (int)FontCall.WithFallbacks:
                {
                    _fonts.Add(_creator.EmbedFontWithDefaultFallbacks(PdfBundledFonts.OpenOrThrow(family, _choices.Flag(), _choices.Flag())));
                    break;
                }

            case (int)FontCall.Flow:
                {
                    _fonts.Add(_choices.Flag() ? _creator.CreateFlowOptions().BodyFont : _creator.CreateFlowOptions(family, PdfBundledFontFamily.Serif).BodyFont);
                    break;
                }

            case (int)FontCall.Sources:
                {
                    var source = PdfBundledFonts.OpenOrThrow(family, _choices.Flag(), false);
                    var heading = _choices.Flag() ? source : PdfBundledFonts.OpenOrThrow(family, true, false);
                    _fonts.Add(_creator.CreateFlowOptions(source, heading).BodyFont);
                    break;
                }

            case (int)FontCall.Options:
                {
                    _fonts.Add(_creator.EmbedFont(PdfBundledFonts.OpenOrThrow(family, false, false), PdfEmbeddedFontOptions.Default));
                    break;
                }

            default:
                {
                    _fonts.Add(_creator.EmbedBundledFont(family, _choices.Flag(), _choices.Flag()));
                    break;
                }
        }
    }

    /// <summary>Adds a document part.</summary>
    /// <param name="depth">How deep the part is.</param>
    /// <returns>The part.</returns>
    private PdfDocumentPartItem MakePart(int depth)
    {
        if (depth > 1 || _choices.Flag())
        {
            var first = _choices.Next(_creator.PageCount + 1);
            var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
            if (_choices.Flag())
            {
                metadata[_choices.Flag() ? "Record" : string.Empty] = Text();
            }

            return PdfDocumentPartItem.Leaf(first, first + _choices.Next(MaximumCalls)) with { Metadata = metadata };
        }

        return PdfDocumentPartItem.Of(MakePart(depth + 1), MakePart(depth + 1));
    }

    /// <summary>Attaches a file to the document or to a structure element.</summary>
    private void AddAttachment()
    {
        var spec = new PdfAttachmentSpec($"file{_choices.Next(MaximumCalls)}.txt", _choices.Uncommon() ? [] : "data"u8.ToArray())
        {
            MimeType = _choices.Pick(MimeTypes),
            Relationship = _choices.Flag() ? PdfFileRelationship.Data : null,
            Compress = _choices.Flag(),
            Description = _choices.Uncommon() ? Text() : null,
            Created = _choices.Uncommon() ? DateTimeOffset.UnixEpoch : null,
            Modified = _choices.Uncommon() ? DateTimeOffset.UnixEpoch : null,
        };
        if (_elements.Count > 0 && _choices.Flag())
        {
            _ = _creator.AddAssociatedFile(_elements[_choices.Next(_elements.Count)], spec);
            return;
        }

        _ = _creator.AddAssociatedFile(spec);
    }

    /// <summary>Copies a page of the source in, as a page or as a form.</summary>
    /// <returns>The task.</returns>
    private async Task ImportAsync()
    {
        var page = _choices.Next(_source.PageCount + 1);
        if (_choices.Flag())
        {
            _forms.Add(_creator.ImportPageAsForm(_source, page));
            return;
        }

        if (_choices.Flag())
        {
            _ = await _creator.AddPageAsync(_source, page, _cancellationToken);
            return;
        }

        _ = _creator.AddPage(_source, page);
    }
}
