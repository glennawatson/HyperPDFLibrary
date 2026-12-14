// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.ImageFiles;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// Creates a new document from text, images, shadings, patterns and existing pages. Add fonts and images, draw pages with
/// <see cref="BeginPage(float, float)"/>, and save. Fonts used by new text are embedded and cut down to the glyphs used;
/// a tagged document gets a structure tree whose marked content ids and parent tree are written for the pages. Objects are
/// kept in a <see cref="PdfDocumentBuilder"/> and written with a classic cross-reference table. Not thread-safe.
/// </summary>
[DebuggerDisplay("PdfDocumentCreator: {_builder.PageCount} pages, tagged {Tags != null}")]
public sealed class PdfDocumentCreator
{
    /// <summary>The entries of a page dictionary.</summary>
    private const int PageEntries = 9;

    /// <summary>The entries of an opacity graphics state: its type and the fill and stroke opacity.</summary>
    private const int OpacityStateEntries = 3;

    /// <summary>The values each attachment takes in the name tree: its name and its file specification.</summary>
    private const int NameTreeEntryLength = 2;

    /// <summary>The bundled font families consulted in order for automatic backup glyph resolution.</summary>
    private static readonly PdfBundledFontFamily[] DefaultFallbackFamilies =
    [
        PdfBundledFontFamily.Symbol,
        PdfBundledFontFamily.Dingbats,
        PdfBundledFontFamily.Emoji,
    ];

    /// <summary>The document being built.</summary>
    private readonly PdfDocumentBuilder _builder = new();

    /// <summary>The options.</summary>
    private readonly PdfDocumentCreatorOptions _options;

    /// <summary>The flow defaults with fonts owned by this document.</summary>
    private PdfFlowOptions? _defaultFlowOptions;

    /// <summary>Bundled faces embedded through this creator, keyed by family and style.</summary>
    private Dictionary<BundledFace, PdfCanvasFont>? _bundledFonts;

    /// <summary>The first font, kept without a collection when it is the only one.</summary>
    private PdfCanvasFont? _firstFont;

    /// <summary>Fonts after the first, for checking that all are embedded.</summary>
    private List<PdfCanvasFont>? _otherFonts;

    /// <summary>Shared font resources for opening bundled default backup fonts.</summary>
    private PdfFontResources? _defaultFallbackResources;

    /// <summary>Lazily embedded default backup fonts indexed by <see cref="DefaultFallbackFamilies"/>.</summary>
    private PdfCanvasFont?[]? _defaultFallbackFonts;

    /// <summary>The importers of pages from other documents, one for each source so shared objects are copied once.</summary>
    private Dictionary<PdfDocument, PdfPageImporter>? _importers;

    /// <summary>The pages of other documents copied as forms, so each is copied once.</summary>
    private Dictionary<(PdfDocument Source, int Page), PdfImportedPage>? _importedForms;

    /// <summary>The document part hierarchy written when the document is finished, or <see langword="null"/> for none.</summary>
    private PdfDocumentPartTree? _documentParts;

    /// <summary>The files associated with the whole document.</summary>
    private List<PdfObjectId>? _documentFiles;

    /// <summary>The files associated with pages not yet finished, by page.</summary>
    private Dictionary<PdfObjectId, List<PdfObjectId>>? _pageFiles;

    /// <summary>The embedded files listed among the attachments, by their unique name.</summary>
    private Dictionary<string, PdfObjectId>? _embeddedNames;

    /// <summary>The resource set of the last page that finished, kept for the next page to reuse.</summary>
    private PdfPageResources? _spareResources;

    /// <summary>The report once the document is finished.</summary>
    private PdfCreationReport? _report;

    /// <summary>The number of pages copied from other documents.</summary>
    private int _importedPages;

    /// <summary>The graphics states that set an opacity, keyed by the opacity, made when a watermark first needs one.</summary>
    private Dictionary<float, PdfObjectId>? _opacityStates;

    /// <summary>Headers and footers whose forms are written when the document is finished and the page count is known.</summary>
    private List<PageBandJob>? _bandJobs;

    /// <summary>The outline entries added by flow headings, in reading order.</summary>
    private List<FlowOutlineEntry>? _outline;

    /// <summary>Initializes a new instance of the <see cref="PdfDocumentCreator"/> class.</summary>
    /// <param name="options">How the document is described and structured.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public PdfDocumentCreator(PdfDocumentCreatorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _builder.Version = options.UaClaim == PdfUaConformance.Part1 ? PdfHeaderVersion.Pdf17 : PdfHeaderVersion.Pdf20;
        if (options.Tagged)
        {
            Tags = new(_builder, options.UaClaim == PdfUaConformance.Part2, _builder.Version == PdfHeaderVersion.Pdf20);
        }
    }

    /// <summary>Gets the structure tree, or <see langword="null"/> when the document is not tagged.</summary>
    public PdfTagTree? Tags { get; }

    /// <summary>Gets the document's objects, which fonts, images, shadings and patterns are added to.</summary>
    public IPdfObjectSink Sink => _builder;

    /// <summary>Gets the number of pages added so far.</summary>
    public int PageCount => _builder.PageCount;

    /// <summary>Gets the document being built.</summary>
    internal PdfDocumentBuilder Builder => _builder;

    /// <summary>Gets how the document is described and structured.</summary>
    internal PdfDocumentCreatorOptions Options => _options;

    /// <summary>Gets or sets the content size of the last page that ended, which the next page's buffer starts at so it does not grow and copy; zero before any page ends.</summary>
    internal int ContentCapacityHint { get; set; }

    /// <summary>Starts embedding a font; text drawn with it is shaped and its glyphs are recorded.</summary>
    /// <param name="source">The font, opened with <see cref="PdfFontSource.Open(byte[], int)"/>.</param>
    /// <returns>The font to draw with.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PdfCanvasFont EmbedFont(PdfFontSource source) => EmbedFont(source, _options.FontOptions);

    /// <summary>Starts embedding a font; text drawn with it is shaped and its glyphs are recorded.</summary>
    /// <param name="source">The font, opened with <see cref="PdfFontSource.Open(byte[], int)"/>.</param>
    /// <param name="options">How the font is embedded and how text is shaped.</param>
    /// <returns>The font to draw with.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfCanvasFont EmbedFont(PdfFontSource source, PdfEmbeddedFontOptions options)
    {
        ThrowIfFinished();
        var font = PdfCanvasFont.FromEmbedded(PdfEmbeddedFont.Create(_builder, source, options));
        if (_options.UseDefaultFallbackFonts)
        {
            font = font.WithFallbackHost(this);
        }

        TrackFont(font);
        return font;
    }

    /// <summary>
    /// Embeds the bundled license-compatible backup fonts (<see cref="PdfBundledFontFamily.Symbol"/>,
    /// <see cref="PdfBundledFontFamily.Dingbats"/>, and <see cref="PdfBundledFontFamily.Emoji"/>) for math, symbols,
    /// dingbats, and monochrome emoji fallback.
    /// </summary>
    /// <returns>The ordered list of embedded default fallback fonts.</returns>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public IReadOnlyList<PdfCanvasFont> EmbedDefaultFallbacks()
    {
        ThrowIfFinished();
        _defaultFallbackFonts ??= new PdfCanvasFont?[DefaultFallbackFamilies.Length];
        var resources = _defaultFallbackResources ??= new();
        var result = new PdfCanvasFont[DefaultFallbackFamilies.Length];
        for (var i = 0; i < DefaultFallbackFamilies.Length; i++)
        {
            var source = Required.Value(PdfBundledFonts.Open(resources, DefaultFallbackFamilies[i], false, false).Source);
            result[i] = _defaultFallbackFonts[i] ??= EmbedFallbackFontWithoutDefaultHost(source);
        }

        return result;
    }

    /// <summary>
    /// Starts embedding a primary font configured with the bundled symbol, dingbats, and monochrome emoji backup fonts
    /// in its explicit <see cref="PdfCanvasFont.Fallbacks"/> list.
    /// </summary>
    /// <param name="source">The primary font source.</param>
    /// <returns>The primary font configured with the bundled default fallback chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PdfCanvasFont EmbedFontWithDefaultFallbacks(PdfFontSource source) =>
        EmbedFont(source).WithFallbacks(EmbedDefaultFallbacks());

    /// <summary>Adds one of the 14 built-in fonts. A document that uses one cannot claim PDF/UA, which needs every font embedded.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The font to draw with.</returns>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfCanvasFont AddBuiltInFont(AppearanceFont font)
    {
        ThrowIfFinished();
        var added = PdfCanvasFont.FromBuiltIn(_builder, font);
        if (_options.UseDefaultFallbackFonts)
        {
            added = added.WithFallbackHost(this);
        }

        TrackFont(added);
        return added;
    }

    /// <summary>Adds a JPEG, keeping its bytes.</summary>
    /// <param name="jpeg">The JPEG file's bytes.</param>
    /// <param name="options">The colour space and interpolation.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentException">The bytes are not a JPEG that PDF can carry.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfCreatedImage AddJpeg(ReadOnlySpan<byte> jpeg, PdfImageOptions options)
    {
        ThrowIfFinished();
        return PdfImageWriter.AddJpeg(_builder, jpeg, options);
    }

    /// <summary>Adds decoded pixels as a lossless image.</summary>
    /// <param name="image">The pixels.</param>
    /// <param name="options">The colour space, interpolation and stencil choice.</param>
    /// <param name="cancellationToken">Cancels the encoding between its steps.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentException">The pixels do not fill the image.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public PdfCreatedImage AddRaster(PdfRasterImage image, PdfImageOptions options, CancellationToken cancellationToken)
    {
        ThrowIfFinished();
        return PdfImageWriter.AddRaster(_builder, image, options, cancellationToken);
    }

    /// <summary>
    /// Adds a picture file as an image: a JPEG keeps its bytes, and a PNG, GIF, BMP or TIFF is decoded and stored losslessly,
    /// with its transparency as a soft mask and a one-bit picture fax coded.
    /// </summary>
    /// <param name="file">The picture file's bytes.</param>
    /// <param name="cancellationToken">Cancels the decode and the encoding between their steps.</param>
    /// <returns>The image.</returns>
    /// <exception cref="NotSupportedException">The bytes are not a JPEG, PNG, GIF, BMP or TIFF picture.</exception>
    /// <exception cref="InvalidDataException">The picture is damaged, or uses a feature or size this library does not read.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public PdfCreatedImage AddImageFile(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        ThrowIfFinished();
        return PdfImageFiles.Detect(file) == PdfImageFileFormat.Jpeg
            ? PdfImageWriter.AddJpeg(_builder, file, PdfImageOptions.Default)
            : PdfImageWriter.AddRaster(_builder, PdfImageFiles.Decode(file, cancellationToken), PdfImageOptions.Default, cancellationToken);
    }

    /// <summary>Starts a page.</summary>
    /// <param name="width">The page width in points.</param>
    /// <param name="height">The page height in points.</param>
    /// <returns>The canvas to draw on; call <see cref="PdfPageCanvas.Finish"/> to add the page.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfPageCanvas BeginPage(float width, float height)
    {
        ThrowIfFinished();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        // A size that is not a number passes the checks above and would be written as a page with no area.
        if (!float.IsFinite(width) || !float.IsFinite(height))
        {
            throw new ArgumentOutOfRangeException(float.IsFinite(width) ? nameof(height) : nameof(width), "A page size must be finite.");
        }

        return new(this, _builder.Reserve(), width, height);
    }

    /// <summary>Copies a page of another document as the next page. The copy keeps the page's content, resources, boxes, rotation and annotations, and is not tagged.</summary>
    /// <param name="source">The document to copy from.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns>The new page's object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page of <paramref name="source"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfObjectId AddPage(PdfDocument source, int pageIndex)
    {
        ThrowIfFinished();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, source.PageCount);
        var importers = _importers ??= [with(ReferenceEqualityComparer.Instance)];
        ref var importer = ref CollectionsMarshal.GetValueRefOrAddDefault(importers, source, out _);
        importer ??= new(_builder, source);
        _importedPages++;
        return importer.ImportPage(PdfDocumentPages.GetPage(source, pageIndex), PdfAnnotationFilter.All);
    }

    /// <summary>
    /// Copies a page of another document as a vector form XObject to draw behind or in front of new pages, such as a letterhead
    /// or a preprinted form. The form shows the page's crop box turned upright. The page's annotations, links and actions are
    /// not copied. Asking for the same page of the same document again returns the same form, so it is stored once. An
    /// encrypted source is read with the password it was opened with; the copy is written with this document's settings.
    /// </summary>
    /// <param name="source">The document to copy from.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns>The form and its size.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page of <paramref name="source"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfImportedPage ImportPageAsForm(PdfDocument source, int pageIndex)
    {
        ThrowIfFinished();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, source.PageCount);
        var forms = _importedForms ??= [];
        if (forms.TryGetValue((source, pageIndex), out var known))
        {
            return known;
        }

        var importers = _importers ??= [with(ReferenceEqualityComparer.Instance)];
        ref var importer = ref CollectionsMarshal.GetValueRefOrAddDefault(importers, source, out _);
        importer ??= new(_builder, source);
        var page = PdfDocumentPages.GetPage(source, pageIndex);
        var box = page.CropBox;
        var form = importer.ImportForm(page, box, PdfAnnotationFilter.None, true);
        PdfPageImporter.GetDisplayedSize(box, page.Rotation, out var width, out var height);
        var imported = new PdfImportedPage(form, width, height);
        forms.Add((source, pageIndex), imported);
        return imported;
    }

    /// <summary>
    /// Embeds a file and associates it with the whole document (<c>/AF</c> of the catalog, ISO 32000-2 14.13), such as the data a
    /// report was made from or the XML of an invoice. The file is also listed among the document's attachments. Its relationship
    /// defaults to <see cref="AssociatedFiles.PdfFileRelationship.Unspecified"/> and its MIME type to
    /// <c>application/octet-stream</c>, so the entries PDF/A-3 and PDF/A-4f ask for are always written. Embedding an invoice's
    /// XML does not by itself make a document conform to an e-invoicing standard; check the XML against its schema separately.
    /// </summary>
    /// <param name="spec">The file.</param>
    /// <returns>The file specification's object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is empty or the MIME type is not valid.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfObjectId AddAssociatedFile(PdfAttachmentSpec spec)
    {
        ThrowIfFinished();
        ArgumentNullException.ThrowIfNull(spec);
        var id = CreatedFileWriter.Write(_builder, spec);
        (_documentFiles ??= []).Add(id);
        AddEmbeddedName(spec.Name, id);
        return id;
    }

    /// <summary>Embeds a file and associates it with a structure element, such as the data behind a table or chart.</summary>
    /// <param name="element">The element, made by <see cref="Tags"/>.</param>
    /// <param name="spec">The file.</param>
    /// <returns>The file specification's object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is empty or the MIME type is not valid.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfObjectId AddAssociatedFile(PdfTagElement element, PdfAttachmentSpec spec)
    {
        ThrowIfFinished();
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(spec);
        var id = CreatedFileWriter.Write(_builder, spec);
        element.AssociatedFiles.Add(id);
        AddEmbeddedName(spec.Name, id);
        return id;
    }

    /// <summary>
    /// Sets the document part hierarchy (PDF 2.0 <c>/DPartRoot</c>), which is written when the document is finished, with each
    /// page pointing at its leaf part. It must hold the pages in order, each part a run of pages after the part before.
    /// Writing parts does not claim PDF/VT conformance.
    /// </summary>
    /// <param name="tree">The hierarchy, or <see langword="null"/> to write none.</param>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public void SetDocumentParts(PdfDocumentPartTree? tree)
    {
        ThrowIfFinished();
        _documentParts = tree;
    }

    /// <summary>Copies a page of another document as the next page.</summary>
    /// <param name="source">The document to copy from.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <param name="cancellationToken">Cancels before the page is copied.</param>
    /// <returns>The new page's object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page of <paramref name="source"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public ValueTask<PdfObjectId> AddPageAsync(PdfDocument source, int pageIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(AddPage(source, pageIndex));
    }

    /// <summary>Finishes the document: embeds the fonts, writes the structure tree and the metadata. Calling it again returns the same report.</summary>
    /// <returns>What the document contains and what it could not promise.</returns>
    public PdfCreationReport Finish()
    {
        if (_report is not null)
        {
            return _report;
        }

        var notes = new List<string>();

        // Header and footer text is drawn before the fonts are finished, so the glyphs it uses are kept in the subsets.
        if (_bandJobs is { } jobs)
        {
            PageBandWriter.WriteAll(this, jobs, _builder.PageCount);
            _bandJobs = null;
        }

        if (_outline is { Count: > 0 } outline)
        {
            FlowOutlineWriter.Write(_builder, outline);
        }

        if (_documentParts is { } parts)
        {
            DocumentPartTreeWriter.Write(_builder, parts);
        }

        PdfEmbeddedFont.FinishAll(_builder);
        var claim = DecideClaim(notes);
        var created = (_options.Clock ?? TimeProvider.System).GetUtcNow();
        WriteCatalog(created, claim);
        _report = new(_builder.PageCount, Tags is not null, claim != PdfUaConformance.None, [.. notes]);
        return _report;
    }

    /// <summary>Finishes the document and writes it into a new array.</summary>
    /// <returns>The file bytes.</returns>
    /// <exception cref="PdfException">A value cannot be written.</exception>
    public byte[] ToArray()
    {
        _ = Finish();
        return _builder.ToArray();
    }

    /// <summary>Finishes the document and writes it to a stream.</summary>
    /// <param name="destination">The stream.</param>
    /// <returns>What the document contains and what it could not promise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="PdfException">A value cannot be written.</exception>
    public PdfCreationReport Save(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var report = Finish();
        _builder.Save(destination);
        return report;
    }

    /// <summary>Finishes the document and writes it to a stream, writing to the stream asynchronously.</summary>
    /// <param name="destination">The stream.</param>
    /// <param name="cancellationToken">Cancels the write to the stream.</param>
    /// <returns>What the document contains and what it could not promise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="PdfException">A value cannot be written.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async ValueTask<PdfCreationReport> SaveAsync(Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var report = Finish();
        await _builder.SaveAsync(destination, cancellationToken).ConfigureAwait(false);
        return report;
    }

    /// <summary>Gets A4 flow settings with bundled regular and bold sans-serif fonts embedded in this document.</summary>
    /// <returns>The defaults, with fonts that can only be used in this document.</returns>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfFlowOptions CreateFlowOptions()
    {
        ThrowIfFinished();
        return _defaultFlowOptions ??= CreateFlowOptions(PdfBundledFontFamily.Sans, PdfBundledFontFamily.Sans);
    }

    /// <summary>Gets A4 flow settings with a regular body face and a bold heading face from the bundled fonts.</summary>
    /// <param name="bodyFamily">The family used for body text.</param>
    /// <param name="headingFamily">The family used for headings and table headers.</param>
    /// <returns>The settings, with fonts embedded in this document.</returns>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A family is not defined.</exception>
    public PdfFlowOptions CreateFlowOptions(PdfBundledFontFamily bodyFamily, PdfBundledFontFamily headingFamily)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)bodyFamily, (uint)PdfBundledFontFamily.Emoji);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)headingFamily, (uint)PdfBundledFontFamily.Emoji);
        return new(EmbedBundledFont(bodyFamily, bold: false, italic: false)) { HeadingFont = EmbedBundledFont(headingFamily, bold: true, italic: false) };
    }

    /// <summary>
    /// Gets A4 flow settings that use your own fonts, such as a licensed brand typeface, for body text and headings. Both are
    /// embedded and cut down to the glyphs used, or embedded whole when their licence forbids subsetting. Characters a font
    /// does not have are drawn with the bundled sans-serif face of the same weight, so text never drops out.
    /// </summary>
    /// <param name="bodyFont">The body font, opened with <see cref="PdfFontSource.OpenOrThrow(byte[])"/> or <see cref="PdfFontSource.OpenStyle"/>.</param>
    /// <param name="headingFont">The font of headings and table headers, often the bold face of the same family.</param>
    /// <returns>The settings, with fonts embedded in this document.</returns>
    /// <exception cref="ArgumentNullException">A font is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    public PdfFlowOptions CreateFlowOptions(PdfFontSource bodyFont, PdfFontSource headingFont)
    {
        ArgumentNullException.ThrowIfNull(bodyFont);
        ArgumentNullException.ThrowIfNull(headingFont);
        ThrowIfFinished();
        var body = EmbedFont(bodyFont).WithFallbacks([EmbedBundledFont(PdfBundledFontFamily.Sans, bodyFont.IsBold, bodyFont.IsItalic)]);
        var heading = ReferenceEquals(bodyFont, headingFont) ? body : EmbedFont(headingFont).WithFallbacks([EmbedBundledFont(PdfBundledFontFamily.Sans, headingFont.IsBold, headingFont.IsItalic)]);
        return new(body) { HeadingFont = heading };
    }

    /// <summary>Embeds a bundled face without reading a file or using system fonts, reusing it within this document.</summary>
    /// <param name="family">The bundled font family.</param>
    /// <param name="bold">Whether to select the bold face where available.</param>
    /// <param name="italic">Whether to select the italic face where available.</param>
    /// <returns>The font bound to this document.</returns>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The family is not defined.</exception>
    public PdfCanvasFont EmbedBundledFont(PdfBundledFontFamily family, bool bold, bool italic)
    {
        ThrowIfFinished();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)family, (uint)PdfBundledFontFamily.Emoji);
        var hasStyles = family is PdfBundledFontFamily.Sans or PdfBundledFontFamily.Serif or PdfBundledFontFamily.Fixed;
        var key = new BundledFace(family, hasStyles && bold, hasStyles && italic);
        ref var font = ref CollectionsMarshal.GetValueRefOrAddDefault(_bundledFonts ??= [], key, out _);
        return font ??= EmbedFont(PdfBundledFonts.OpenOrThrow(key.Family, key.Bold, key.Italic));
    }

    /// <summary>Lays blocks out on new A4 pages using the bundled fonts, without requiring font setup.</summary>
    /// <param name="blocks">The blocks in reading order. An empty collection adds no pages.</param>
    /// <param name="cancellationToken">Cancels the layout between blocks and pages.</param>
    /// <returns>The number of pages added.</returns>
    /// <exception cref="ArgumentNullException">The block collection or a block is null.</exception>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public int AddFlow(IReadOnlyList<PdfFlowBlock> blocks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ThrowIfFinished();
        cancellationToken.ThrowIfCancellationRequested();
        return blocks.Count == 0 ? 0 : PdfTextFlow.Add(this, blocks, CreateFlowOptions(), cancellationToken);
    }

    /// <summary>Gets a resource set for a page, reusing the one a finished page gave back.</summary>
    /// <returns>An empty resource set.</returns>
    internal PdfPageResources RentResources()
    {
        var spare = _spareResources;
        if (spare is null)
        {
            return new(_builder);
        }

        _spareResources = null;
        return spare;
    }

    /// <summary>Gets a graphics state that sets the fill and stroke opacity, made once per opacity.</summary>
    /// <param name="opacity">The opacity from 0 to 1.</param>
    /// <returns>The graphics state's object.</returns>
    internal PdfObjectId GetOpacityState(float opacity)
    {
        ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(_opacityStates ??= [], opacity, out var exists);
        if (!exists)
        {
            var dictionary = new PdfDictionary(_builder.Owner, OpacityStateEntries);
            dictionary.Set(KnownName.Type, PdfValue.FromName(_builder.Names.Intern("ExtGState")));
            dictionary.Set(_builder.Names.Intern("ca"), PdfValue.FromReal(opacity));
            dictionary.Set(_builder.Names.Intern("CA"), PdfValue.FromReal(opacity));
            state = _builder.Add(PdfValue.FromDictionary(dictionary));
        }

        return state;
    }

    /// <summary>Queues a header or footer whose form is written when the document is finished.</summary>
    /// <param name="job">The band and where it goes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddBandJob(in PageBandJob job) => (_bandJobs ??= []).Add(job);

    /// <summary>Adds an outline entry for a flow heading.</summary>
    /// <param name="entry">The entry.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddOutlineEntry(in FlowOutlineEntry entry) => (_outline ??= []).Add(entry);

    /// <summary>Starts drawing a form XObject the size of a page into an object reserved earlier.</summary>
    /// <param name="form">The reserved object.</param>
    /// <param name="width">The width in points.</param>
    /// <param name="height">The height in points.</param>
    /// <returns>The canvas; call <see cref="PdfPageCanvas.FinishAsForm"/> to write the form.</returns>
    internal PdfPageCanvas BeginForm(PdfObjectId form, float width, float height) => new(this, form, width, height);

    /// <summary>Takes back the resources of a page that is finished or abandoned, so the next page reuses them.</summary>
    /// <param name="resources">The page's resources, or <see langword="null"/>.</param>
    internal void ReturnResources(PdfPageResources? resources)
    {
        if (resources is null)
        {
            return;
        }

        resources.Clear();
        _spareResources = resources;
    }

    /// <summary>Embeds a file and associates it with a page.</summary>
    /// <param name="page">The page's object.</param>
    /// <param name="spec">The file.</param>
    /// <returns>The file specification's object.</returns>
    internal PdfObjectId AddPageAssociatedFile(PdfObjectId page, PdfAttachmentSpec spec)
    {
        ThrowIfFinished();
        ArgumentNullException.ThrowIfNull(spec);
        var id = CreatedFileWriter.Write(_builder, spec);
        var files = _pageFiles ??= [];
        ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(files, page, out _);
        (list ??= []).Add(id);
        AddEmbeddedName(spec.Name, id);
        return id;
    }

    /// <summary>Writes a finished page's content and dictionary and adds the page.</summary>
    /// <param name="page">The page object reserved by <see cref="BeginPage(float, float)"/>.</param>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <param name="resources">The page's resources, or <see langword="null"/> when nothing was added to them.</param>
    /// <param name="content">The content stream's bytes.</param>
    /// <param name="annotations">The page's annotations, or <see langword="null"/> for none.</param>
    internal void CompletePage(PdfObjectId page, float width, float height, PdfPageResources? resources, byte[] content, List<PdfObjectId>? annotations)
    {
        ThrowIfFinished();
        var owner = _builder.Owner;
        var dictionary = new PdfDictionary(owner, PageEntries);
        dictionary.Set(KnownName.MediaBox, PdfValue.FromArray(PdfArray.FromNumbers(owner, [0F, 0F, width, height])));
        dictionary.Set(KnownName.Resources, PdfValue.FromDictionary(resources?.ToDictionary() ?? new PdfDictionary(owner)));
        var stream = new PdfStream(new(owner), content);
        dictionary.Set(KnownName.Contents, PdfValue.FromReference(_builder.Add(PdfValue.FromStream(stream))));
        if (annotations is { Count: > 0 })
        {
            var annots = new PdfArray(owner, annotations.Count);
            foreach (var annotation in annotations)
            {
                annots.Add(PdfValue.FromReference(annotation));
            }

            dictionary.Set(_builder.Names.Intern("Annots"), PdfValue.FromArray(annots));
        }

        if (_pageFiles is not null && _pageFiles.Remove(page, out var pageFiles))
        {
            dictionary.Set(_builder.Names.Intern("AF"), PdfValue.FromArray(CreatedFileWriter.ToArray(pageFiles)));
        }

        if (Tags is not null)
        {
            dictionary.Set(KnownName.Tabs, PdfValue.FromName(_builder.Names.Intern("S")));
            if (Tags.TryGetStructParents(page, out var key))
            {
                dictionary.Set(KnownName.StructParents, PdfValue.FromInteger(key));
            }
        }

        _ = _builder.AddPage(page, dictionary);
    }

    /// <summary>Resolves and lazily embeds the first bundled default backup font that supports <paramref name="cluster"/>.</summary>
    /// <param name="cluster">The UTF-16 grapheme cluster slice.</param>
    /// <param name="fallbackFont">Receives the embedded fallback font when resolved.</param>
    /// <returns><see langword="true"/> when a bundled backup font supports <paramref name="cluster"/>.</returns>
    internal bool TryResolveDefaultFallback(ReadOnlySpan<char> cluster, [NotNullWhen(true)] out PdfCanvasFont? fallbackFont)
    {
        var resources = _defaultFallbackResources ??= new();
        for (var i = 0; i < DefaultFallbackFamilies.Length; i++)
        {
            var source = Required.Value(PdfBundledFonts.Open(resources, DefaultFallbackFamilies[i], false, false).Source);
            if (!FontFallbackResolver.SupportsCluster(source, cluster))
            {
                continue;
            }

            if (_defaultFallbackFonts?[i] is { } existing)
            {
                fallbackFont = existing;
                return true;
            }

            if (_report is not null)
            {
                break;
            }

            _defaultFallbackFonts ??= new PdfCanvasFont?[DefaultFallbackFamilies.Length];
            var embedded = EmbedFallbackFontWithoutDefaultHost(source);
            _defaultFallbackFonts[i] = embedded;
            fallbackFont = embedded;
            return true;
        }

        fallbackFont = null;
        return false;
    }

    /// <summary>Adds a reason when a condition holds.</summary>
    /// <param name="reasons">Receives the reason.</param>
    /// <param name="condition">Whether the reason applies.</param>
    /// <param name="reason">The reason.</param>
    private static void AddIf(List<string> reasons, bool? condition, string reason)
    {
        if (condition == true)
        {
            reasons.Add(reason);
        }
    }

    /// <summary>Embeds a bundled default fallback font without attaching a recursive default fallback host.</summary>
    /// <param name="source">The bundled font source.</param>
    /// <returns>The embedded canvas font.</returns>
    private PdfCanvasFont EmbedFallbackFontWithoutDefaultHost(PdfFontSource source)
    {
        var font = PdfCanvasFont.FromEmbedded(PdfEmbeddedFont.Create(_builder, source, _options.FontOptions));
        TrackFont(font);
        return font;
    }

    /// <summary>Retains a font so the PDF/UA claim can check it when the document is finished.</summary>
    /// <param name="font">The font used by this document.</param>
    private void TrackFont(PdfCanvasFont font)
    {
        if (_firstFont is null)
        {
            _firstFont = font;
        }
        else
        {
            (_otherFonts ??= []).Add(font);
        }
    }

    /// <summary>Decides which PDF/UA part, if any, the document can claim, and notes why it cannot claim one.</summary>
    /// <param name="notes">Receives the reasons.</param>
    /// <returns>The part to claim, or <see cref="PdfUaConformance.None"/>.</returns>
    private PdfUaConformance DecideClaim(List<string> notes)
    {
        if (_options.UaClaim == PdfUaConformance.None)
        {
            return PdfUaConformance.None;
        }

        var reasons = new List<string>();
        AddIf(reasons, Tags is null, "The document is not tagged.");
        AddIf(reasons, string.IsNullOrWhiteSpace(_options.Title), "The document has no title.");
        AddIf(reasons, string.IsNullOrWhiteSpace(_options.Language), "The document has no language.");
        AddIf(reasons, _firstFont is { IsEmbedded: false } || _otherFonts?.Exists(static font => !font.IsEmbedded) == true, "A built-in font is used, and PDF/UA needs every font embedded.");
        AddIf(reasons, _importedPages > 0, "Pages copied from other documents are not tagged by this document.");

        // Typed scratch slots belong to the builder and can also hold tag-walk storage alongside image work.
        AddIf(reasons, PdfTagDescriptionScan.Count(Tags?.Root, _builder.ImageScratchPools, _options.UaClaim, CancellationToken.None) > 0, "A figure or PDF/UA-1 formula has no required description.");
        if (reasons.Count == 0)
        {
            return _options.UaClaim;
        }

        notes.Add($"The PDF/UA claim was left out. {string.Join(' ', reasons)}");
        return PdfUaConformance.None;
    }

    /// <summary>Writes the catalog entries, the information dictionary and the metadata.</summary>
    /// <param name="created">The creation date.</param>
    /// <param name="claim">The PDF/UA part claimed.</param>
    private void WriteCatalog(DateTimeOffset created, PdfUaConformance claim)
    {
        var catalog = _builder.CatalogEntries;
        if (!string.IsNullOrWhiteSpace(_options.Language))
        {
            catalog.Set(KnownName.Lang, PdfValue.FromString(PdfText.Encode(_options.Language)));
        }

        if (Tags is { } tags)
        {
            catalog.Set(KnownName.StructTreeRoot, PdfValue.FromReference(tags.Finish()));
            var markInfo = new PdfDictionary(_builder.Owner);
            markInfo.Set(_builder.Names.Intern("Marked"), PdfValue.FromBoolean(true));
            catalog.Set(KnownName.MarkInfo, PdfValue.FromDictionary(markInfo));
        }

        if (!string.IsNullOrWhiteSpace(_options.Title))
        {
            var preferences = new PdfDictionary(_builder.Owner);
            preferences.Set(_builder.Names.Intern("DisplayDocTitle"), PdfValue.FromBoolean(true));
            catalog.Set(KnownName.ViewerPreferences, PdfValue.FromDictionary(preferences));
        }

        WriteFiles(catalog);
        catalog.Set(KnownName.Metadata, PdfValue.FromReference(CreatedMetadata.AddXmp(_builder, _options, created, (int)claim)));
        _builder.InfoId = CreatedMetadata.AddInfo(_builder, _options, created);
    }

    /// <summary>Throws when the document is finished.</summary>
    /// <exception cref="InvalidOperationException">The document is finished.</exception>
    private void ThrowIfFinished()
    {
        if (_report is not null)
        {
            throw new InvalidOperationException("The document is finished and cannot change.");
        }
    }

    /// <summary>Lists a file among the document's attachments under a name no other file has.</summary>
    /// <param name="name">The file's name.</param>
    /// <param name="id">The file specification's object.</param>
    private void AddEmbeddedName(string name, PdfObjectId id)
    {
        var names = _embeddedNames ??= [with(StringComparer.Ordinal)];
        var key = name;
        for (var copy = 2; names.ContainsKey(key); copy++)
        {
            key = string.Create(CultureInfo.InvariantCulture, $"{name} ({copy})");
        }

        names.Add(key, id);
    }

    /// <summary>Writes the document's associated files and the attachments name tree into the catalog.</summary>
    /// <param name="catalog">The catalog entries.</param>
    private void WriteFiles(PdfDictionary catalog)
    {
        if (_documentFiles is { Count: > 0 } files)
        {
            catalog.Set(_builder.Names.Intern("AF"), PdfValue.FromArray(CreatedFileWriter.ToArray(files)));
        }

        if (_embeddedNames is not { Count: > 0 } embedded)
        {
            return;
        }

        var keys = new List<string>(embedded.Keys);
        var encoded = new List<byte[]>(keys.Count);
        foreach (var key in keys)
        {
            encoded.Add(PdfText.Encode(key));
        }

        var order = new int[keys.Count];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => encoded[a].AsSpan().SequenceCompareTo(encoded[b]));
        var array = new PdfArray(null, keys.Count * NameTreeEntryLength);
        foreach (var index in order)
        {
            array.Add(PdfValue.FromString(encoded[index]));
            array.Add(PdfValue.FromReference(embedded[keys[index]]));
        }

        var tree = new PdfDictionary(null);
        tree.Set(KnownName.Names, PdfValue.FromArray(array));
        var namesDictionary = catalog.GetDictionary(KnownName.Names) ?? new PdfDictionary(null);
        namesDictionary.Set(KnownName.EmbeddedFiles, PdfValue.FromReference(_builder.Add(PdfValue.FromDictionary(tree))));
        catalog.Set(KnownName.Names, PdfValue.FromDictionary(namesDictionary));
    }

    /// <summary>Identifies a bundled font face within a document.</summary>
    /// <param name="Family">The family of the face.</param>
    /// <param name="Bold">Whether the face is bold.</param>
    /// <param name="Italic">Whether the face is italic.</param>
    private readonly record struct BundledFace(PdfBundledFontFamily Family, bool Bold, bool Italic);
}
