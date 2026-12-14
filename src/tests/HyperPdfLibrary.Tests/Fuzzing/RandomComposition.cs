// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Layers;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Builds a composition from a tape of choices, using every block, inline, page setup, section break, column layout, layer,
/// stationery, document part and compose option the library offers. Everything it makes is valid input, so composing it must
/// succeed; problems such as missing link targets or oversized content are reported as notes.
/// </summary>
internal sealed partial class RandomComposition
{
    /// <summary>The style added for runs, paragraphs and lists that ask for their own.</summary>
    private const string CustomStyle = "Custom";

    /// <summary>The name given to the document and its author.</summary>
    private const string FuzzName = "Fuzz";

    /// <summary>The most sections in a document.</summary>
    private const int MaximumSections = 3;

    /// <summary>The most blocks a section has after its marker.</summary>
    private const int MaximumBlocks = 8;

    /// <summary>The most layers in a document.</summary>
    private const int MaximumLayers = 4;

    /// <summary>Margins that leave the shortest pages no height for text.</summary>
    private const float CrampedMargin = 80F;

    /// <summary>The body sizes.</summary>
    private static readonly float[] BodySizes = [9F, 7F, 12F];

    /// <summary>The page widths.</summary>
    private static readonly float[] PageWidths = [260F, 180F, 340F];

    /// <summary>The page heights.</summary>
    private static readonly float[] PageHeights = [260F, 150F, 420F];

    /// <summary>The page margins.</summary>
    private static readonly float[] Margins = [24F, 8F, 36F];

    /// <summary>The header and footer distances.</summary>
    private static readonly float[] RunningDistances = [12F, 2F, 30F];

    /// <summary>The column gaps.</summary>
    private static readonly float[] ColumnGaps = [12F, 0F, 30F, 200F];

    /// <summary>The explicit column widths, some with the wrong count or no usable width.</summary>
    private static readonly float[][] ColumnWidths = [[80F, 100F], [50F, 60F, 70F], [-1F, 0F], [120F]];

    /// <summary>The first page numbers a section may start at.</summary>
    private static readonly int[] StartNumbers = [1, 7, 40];

    /// <summary>The names of the document part levels.</summary>
    private static readonly string[][] LevelNames = [[], ["Batch"], ["Batch", "Recipient", "Letter"]];

    /// <summary>The document part keys.</summary>
    private static readonly string[] PartKeys = ["A", "B", "C"];

    /// <summary>The styles a sheet cannot do without.</summary>
    private static readonly string[] EssentialStyles =
    [
        PdfStyleNames.Normal, PdfStyleNames.GetHeading(1), PdfStyleNames.GetHeading(2), PdfStyleNames.GetHeading(3), PdfStyleNames.GetHeading(4),
        PdfStyleNames.GetHeading(5), PdfStyleNames.GetHeading(6), PdfStyleNames.ListBullet, PdfStyleNames.ListNumber, PdfStyleNames.Caption,
        PdfStyleNames.TableText, PdfStyleNames.TableHeader, PdfStyleNames.Header, PdfStyleNames.Footer, PdfStyleNames.Quote,
    ];

    /// <summary>The names a layer may name as its parent.</summary>
    private static readonly string?[] LayerParents = [null, null, null, "L0", "L1", "L2", "Missing"];

    /// <summary>The decisions.</summary>
    private readonly Choices _choices;

    /// <summary>The names given to bookmarks, which stay unique.</summary>
    private int _bookmarks;

    /// <summary>The names given to block ids, which mostly stay unique.</summary>
    private int _ids;

    /// <summary>The marker words written into the body.</summary>
    private int _markers;

    /// <summary>The paper of the section made last.</summary>
    private PdfPageSetup? _setup;

    /// <summary>Initializes a new instance of the <see cref="RandomComposition"/> class.</summary>
    /// <param name="choices">The decisions.</param>
    private RandomComposition(Choices choices)
    {
        _choices = choices;
        Creator = new(new()
        {
            Title = FuzzName,
            Author = FuzzName,
            Language = "en",
            Tagged = !choices.Uncommon(),
            UaClaim = choices.Rare() ? PdfUaConformance.Part1 : PdfUaConformance.None,
            Clock = new FuzzClock(),
        });
        Family = PdfFontFamily.FromBundled(Creator, PdfBundledFontFamily.Sans);
    }

    /// <summary>Gets the document the fonts and images belong to.</summary>
    internal PdfDocumentCreator Creator { get; }

    /// <summary>Gets the regular typeface.</summary>
    private PdfFontFamily Family { get; }

    /// <summary>
    /// Says whether layout refused a document because a tall table could not be finished. A header or footer taller than
    /// its page leaves no room, so only one line goes on each page, and a long table then passes the page limit.
    /// </summary>
    /// <param name="error">The failure.</param>
    /// <returns><see langword="true"/> for that refusal.</returns>
    internal static bool IsRefusal(InvalidOperationException error) => error.Message == "An item could not be placed on any page.";

    /// <summary>Makes a composition and the options it is laid out with.</summary>
    /// <param name="tape">The generated tape.</param>
    /// <returns>The case.</returns>
    internal static RandomCompositionCase Create(byte[] tape)
    {
        var builder = new RandomComposition(new(tape));
        var options = builder.MakeOptions();
        var composition = builder.MakeDocument();

        // Now and then the composition goes after a page the document already has.
        if (builder._choices.Uncommon())
        {
            _ = builder.Creator.BeginPage(1F, 1F).Finish();
        }

        return new(builder.Creator, composition, options);
    }

    /// <summary>Makes the compose options.</summary>
    /// <returns>The options.</returns>
    private PdfComposeOptions MakeOptions() => new()
    {
        Clock = new FuzzClock(),
        CaptureLayout = !_choices.Uncommon(),
        StrictSeverity = _choices.Pick(PdfComposeSeverity.Error, PdfComposeSeverity.Warning, PdfComposeSeverity.Information),
        MaximumPasses = _choices.Rare() ? _choices.Between(1, MaximumSections) : PdfComposeOptions.DefaultMaximumPasses,
        Hyphenator = _choices.Flag() ? new RandomHyphenator(_choices.Next(RandomHyphenator.Modes)) : null,
        FormControls = _choices.Uncommon() ? PdfFormControlMode.PrintOnly : PdfFormControlMode.Interactive,
    };

    /// <summary>Makes the document.</summary>
    /// <returns>The composition.</returns>
    private PdfComposition MakeDocument()
    {
        var styles = MakeStyles();
        var layers = MakeLayers();
        _layerNames = [.. layers.Select(static l => l.Name), "Missing"];
        var sections = new PdfSection[_choices.Between(1, MaximumSections)];
        for (var i = 0; i < sections.Length; i++)
        {
            sections[i] = MakeSection(i);
        }

        return new(styles, sections)
        {
            Title = _choices.Uncommon() ? null : FuzzName,
            Author = _choices.Uncommon() ? null : FuzzName,
            Layers = layers,
            DocumentPartLevels = _choices.Pick(LevelNames),
            DocumentPartRecordLevel = _choices.Next(LevelNames.Length + 1),
            AssociatedFiles = _choices.Rare() ? [MakeAttachment()] : [],
            EndnotesTitle = _choices.Flag() ? "Notes" : null,
        };
    }

    /// <summary>Makes the style sheet: the default one, or a small one without the optional styles.</summary>
    /// <returns>The styles.</returns>
    private PdfStyleSheet MakeStyles()
    {
        var size = _choices.Pick(BodySizes);
        var sheet = _choices.Uncommon() ? MakeSmallStyles(size) : PdfStyleSheet.CreateDefault(Family, size);
        sheet.Add(new(CustomStyle) { BasedOn = PdfStyleNames.Normal, Paragraph = MakeParagraphFormat(), Character = MakeCharacterFormat() });
        if (_choices.Uncommon())
        {
            sheet.Add(new("TOC 1") { BasedOn = PdfStyleNames.Normal, Character = new() { Bold = true } });
        }

        if (_choices.Uncommon())
        {
            sheet.Add(new("Endnote Text") { BasedOn = PdfStyleNames.Normal });
        }

        return sheet;
    }

    /// <summary>Makes a sheet with only the styles the layout cannot do without.</summary>
    /// <param name="size">The body size.</param>
    /// <returns>The styles.</returns>
    private PdfStyleSheet MakeSmallStyles(float size)
    {
        var full = PdfStyleSheet.CreateDefault(Family, size);
        var sheet = new PdfStyleSheet();
        foreach (var name in EssentialStyles)
        {
            sheet.Add(full.Get(name)!);
        }

        return sheet;
    }

    /// <summary>Makes the layers, with the odd empty, repeated or self-nested name.</summary>
    /// <returns>The layers.</returns>
    private PdfLayerDefinition[] MakeLayers()
    {
        if (!_choices.Uncommon())
        {
            return [];
        }

        var layers = new PdfLayerDefinition[_choices.Between(1, MaximumLayers)];
        for (var i = 0; i < layers.Length; i++)
        {
            var name = _choices.Rare() ? _choices.Pick(" ", "L0") : $"L{i}";
            layers[i] = new(name)
            {
                Title = _choices.Flag() ? $"Layer {i}" : null,
                IsVisible = !_choices.Uncommon(),
                IsLocked = _choices.Uncommon(),
                Parent = _choices.Pick(LayerParents),
                Usage = _choices.Flag() ? MakeUsage() : null,
            };
        }

        return layers;
    }

    /// <summary>Makes a layer's usage.</summary>
    /// <returns>The usage.</returns>
    private PdfLayerUsage MakeUsage() => new()
    {
        ViewState = Maybe(),
        PrintState = Maybe(),
        ExportState = Maybe(),
        Creator = _choices.Uncommon() ? FuzzName : null,
        CreatorSubtype = _choices.Flag() ? "Technical" : null,
    };

    /// <summary>Makes an optional flag.</summary>
    /// <returns>The flag.</returns>
    private bool? Maybe() => _choices.Pick<bool?>(null, true, false);

    /// <summary>Makes a section.</summary>
    /// <param name="index">The section's index.</param>
    /// <returns>The section.</returns>
    private PdfSection MakeSection(int index)
    {
        // A section on the same paper as the one before may continue on its page.
        var setup = _setup is { } previous && _choices.Flag() ? previous with { StartPageNumber = MakeStartNumber() } : MakeSetup();
        _setup = setup;
        var blocks = new List<PdfBlock> { PdfParagraph.Of(NextMarker()) };
        var count = _choices.Next(MaximumBlocks);
        for (var i = 0; i < count; i++)
        {
            blocks.Add(MakeBlock(0));
        }

        return new(blocks)
        {
            Setup = setup,
            Header = MakeRunning(),
            Footer = MakeRunning(),
            FirstPageHeader = MakeRunning(),
            FirstPageFooter = MakeRunning(),
            EvenPageHeader = MakeRunning(),
            EvenPageFooter = MakeRunning(),
            Break = index == 0 ? PdfSectionBreak.NextPage : _choices.Pick(PdfSectionBreak.NextPage, PdfSectionBreak.Continuous, PdfSectionBreak.OddPage, PdfSectionBreak.EvenPage),
            Columns = _choices.Uncommon() ? MakeColumns() : null,
            RunningContentOnBlankPages = _choices.Flag(),
            RestartEndnotes = _choices.Flag(),
            Stationery = _choices.Rare() ? MakeStationery() : null,
            DocumentPart = _choices.Uncommon() ? MakeDocumentPart() : null,
        };
    }

    /// <summary>Makes a page setup, mostly a small page so that content spills over several pages.</summary>
    /// <returns>The setup.</returns>
    private PdfPageSetup MakeSetup()
    {
        var margin = _choices.Rare() && _choices.Rare() ? CrampedMargin : _choices.Pick(Margins);
        return new()
        {
            Size = _choices.Rare() ? PdfPageSize.A5 : new(_choices.Pick(PageWidths), _choices.Pick(PageHeights)),
            Orientation = _choices.Rare() ? PdfOrientation.Landscape : PdfOrientation.Portrait,
            MarginTop = margin,
            MarginBottom = margin,
            MarginLeft = margin,
            MarginRight = margin,
            Gutter = _choices.Rare() ? margin : 0F,
            MirrorMargins = _choices.Rare(),
            HeaderDistance = _choices.Pick(RunningDistances),
            FooterDistance = _choices.Pick(RunningDistances),
            DifferentFirstPage = _choices.Uncommon(),
            DifferentOddAndEven = _choices.Uncommon(),
            StartPageNumber = MakeStartNumber(),
            PageNumberFormat = _choices.Uncommon() ? MakeNumberFormat() : PdfNumberFormat.Decimal,
        };
    }

    /// <summary>Makes the number a section's pages start at, mostly carrying on.</summary>
    /// <returns>The number, or <see langword="null"/>.</returns>
    private int? MakeStartNumber() => _choices.Rare() ? _choices.Pick(StartNumbers) : null;

    /// <summary>Makes a header or footer, or none.</summary>
    /// <returns>The content.</returns>
    private PdfRunningContent? MakeRunning()
    {
        if (!_choices.Uncommon())
        {
            return null;
        }

        var blocks = new List<PdfBlock> { new PdfParagraph(MakeInlines(1)) { Style = _choices.Flag() ? PdfStyleNames.Header : null } };
        if (_choices.Uncommon())
        {
            blocks.Add(MakeBlock(1));
        }

        return new(blocks);
    }

    /// <summary>Makes a column layout.</summary>
    /// <returns>The columns.</returns>
    private PdfColumns MakeColumns() => new(_choices.Between(1, MaximumSections))
    {
        Gap = _choices.Pick(ColumnGaps),
        Widths = _choices.Uncommon() ? _choices.Pick(ColumnWidths) : null,
        Rule = _choices.Uncommon() ? MakeSide() : null,
        Balance = _choices.Flag(),
    };

    /// <summary>Makes stationery from pages of another document.</summary>
    /// <returns>The stationery.</returns>
    private PdfStationery MakeStationery()
    {
        var page = ImportStationeryPage();
        if (_choices.Rare())
        {
            return PdfStationery.Behind(page);
        }

        return new()
        {
            Background = _choices.Flag() ? page : null,
            FirstPageBackground = _choices.Uncommon() ? page : null,
            EvenPageBackground = _choices.Uncommon() ? page : null,
            Foreground = _choices.Uncommon() ? page : null,
            Fit = _choices.Pick(PdfStationeryFit.Stretch, PdfStationeryFit.ActualSize, PdfStationeryFit.Contain),
        };
    }

    /// <summary>Writes a one-page letterhead and imports its page.</summary>
    /// <returns>The imported page.</returns>
    private PdfImportedPage ImportStationeryPage()
    {
        const float Width = 200F;
        const float Height = 300F;
        const float Band = 20F;
        var source = new PdfDocumentCreator(new() { Clock = new FuzzClock() });
        var canvas = source.BeginPage(Width, Height);
        try
        {
            canvas.FillRectangle(0F, 0F, 1F, 0F, 0F, Width, Band);
            _ = canvas.Finish();
        }
        finally
        {
            canvas.Dispose();
        }

        using var read = PdfDocumentReader.Open(source.ToArray(), null);
        return Creator.ImportPageAsForm(read, 0);
    }

    /// <summary>Makes a document part of up to three levels.</summary>
    /// <returns>The part.</returns>
    private PdfDocumentPartSpec MakeDocumentPart()
    {
        if (_choices.Rare())
        {
            return PdfDocumentPartSpec.Of(_choices.Pick(PartKeys));
        }

        var path = new string[_choices.Next(MaximumSections + 1)];
        for (var i = 0; i < path.Length; i++)
        {
            path[i] = _choices.Pick(PartKeys);
        }

        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        if (_choices.Flag())
        {
            metadata["Account"] = "1";
        }

        return new(path) { Metadata = metadata };
    }

    /// <summary>Makes a small associated file.</summary>
    /// <returns>The file.</returns>
    private PdfAttachmentSpec MakeAttachment()
    {
        _ids++;
        return new($"data{_ids}.csv", "a,b\n1,2\n"u8.ToArray()) { MimeType = "text/csv", Relationship = PdfFileRelationship.Data };
    }

    /// <summary>Gets a new marker word, which is short enough not to be broken across lines.</summary>
    /// <returns>The word.</returns>
    private string NextMarker()
    {
        _markers++;
        return $"Q{_markers}";
    }

    /// <summary>A clock that always says the same time.</summary>
    internal sealed class FuzzClock : TimeProvider
    {
        /// <summary>The instant the clock shows.</summary>
        private static readonly DateTimeOffset Instant = DateTimeOffset.UnixEpoch.AddDays(1);

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => Instant;
    }
}
