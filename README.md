# HyperPdfLibrary

A managed PDF engine for .NET 10 and .NET 11 on Linux, Windows and macOS. Read, search, create and edit PDFs with the core package. Add a drawing backend to render pages. The library supports trimming and Native AOT.

HyperPdfLibrary is the engine behind [Hyper PDF Viewer](https://github.com/glennawatson/HyperPDF).

## Install

```sh
dotnet add package HyperPdfLibrary
```

For page rendering, choose a backend:

- `HyperPdfLibrary.Render.Managed` runs on the CPU without a native drawing library.
- `HyperPdfLibrary.Render.Skia` uses Skia and supports Skia drawing surfaces.

PDF creation only needs the core package. The managed backend does not reference the Skia package.

## Open a document and read its text

```csharp
using HyperPdfLibrary.Document;

using var document = await PdfDocumentReader.OpenAsync("input.pdf", password: null, CancellationToken.None);
Console.WriteLine($"{document.PageCount} pages");
Console.WriteLine((await PdfDocumentText.GetTextPageAsync(document, 0, CancellationToken.None)).Text);
```

## Render a page

Call `UseManaged()` when you configure drawing services, then pass them when you open the document. You can also supply your own backend through the contracts in `HyperPdfLibrary.Drawing`. Each document keeps the services selected when it opened.

If you choose the Skia package, import `HyperPdfLibrary.Render.Skia` and call `UseSkia()` instead.

For image formats the library cannot decode, set `PdfRenderBackendRegistration.UnsupportedImageDecoder`. The callback receives the image stream and the render operation's cancellation token.

The renderer writes premultiplied BGRA pixels into a buffer you own. `Scale` is device pixels per PDF point.

```csharp
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Rendering;

var cancellationToken = CancellationToken.None;
var drawing = new PdfDrawingServices(new PdfRenderBackendRegistration().UseManaged());
using var document = await PdfDocumentReader.OpenWithAsync("input.pdf", new PdfOpenOptions { DrawingServices = drawing }, cancellationToken);

const float scale = 2f;
var page = PdfDocumentPages.GetPage(document, 0);
PdfPageRenderer.GetPixelSize(page, 0, scale, out var width, out var height);
var stride = checked(width * 4);
var pixels = new byte[checked(height * stride)];

using var renderer = new PdfPageRenderer(document);
if (await renderer.RenderAsync(new PdfTileRequest(0, scale, 0, 0, 0, PdfRenderFlags.Annotations), pixels, width, height, stride, cancellationToken))
{
    var png = PdfRasterFiles.EncodePremultipliedBgra(pixels, width, height, stride, cancellationToken);
    await File.WriteAllBytesAsync("page.png", png, cancellationToken);
}
```

To get a PNG without managing the pixel buffer yourself, use `RenderPngAsync`, or `WritePngAsync` to write straight to a stream. `Dpi` sets the size: the picture is the page size in inches times the resolution, rounded up. Set `Transparent` to leave the parts of the page nothing paints clear instead of white. A page index outside the document throws `ArgumentOutOfRangeException`, and the pixel buffer is returned to the pool before the call ends.

```csharp
using var renderer = new PdfPageRenderer(document);
for (var index = 0; index < document.PageCount; index++)
{
    var png = await renderer.RenderPngAsync(index, PdfPngOptions.Default with { Dpi = 150 }, cancellationToken);
    await File.WriteAllBytesAsync($"page-{index + 1}.png", png, cancellationToken);
}
```

This also works for a document you just created: open `creator.ToArray()` with `new MemoryPdfByteSource(bytes)` and the same drawing services.

A document can be used from many render threads at once. For drawing sessions that take an `IPdfRenderTarget`, use `ManagedRenderTarget` with memory you own.

On the managed backend, `WriteSvg` keeps text outlines and paths as vectors for pages made of solid fills and strokes. For drawings with images or effects that need the PDF compositor, it embeds a CPU-rendered preview instead.

## Create a PDF report from records

`PdfFlowTable.FromRecords` takes records, classes, structs or value tuples. Selectors map each item to a row without reflection. The table wraps cell text and repeats its header across pages.

```csharp
using System.Globalization;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;

var cancellationToken = CancellationToken.None;
Sale[] sales =
[
    new("Installation and setup", new DateOnly(2026, 11, 18), 1240.50m),
    new("Monthly support", new DateOnly(2026, 11, 25), 95m),
    new("Support credit", new DateOnly(2026, 11, 26), -25m),
    new("Extra training (price pending)", new DateOnly(2026, 11, 28), null),
];
var culture = CultureInfo.GetCultureInfo("en-AU");
var style = PdfFlowTableStyle.Report;
var table = PdfFlowTable.FromRecords(
    sales,
    [
        new("Item", static sale => sale.Item) { Width = PdfTableColumnWidth.Proportional(1f) },
        PdfTableColumn<Sale>.Formatted("Date", static sale => sale.Date, "d MMM yyyy", culture),
        PdfTableColumn<Sale>.Formatted("Amount", static sale => sale.Amount, "C2", culture)
            with
            {
                Alignment = PdfTableAlignment.Right,
                StyleCell = static (sale, cell) => sale.Amount is < 0m
                    ? cell with { TextColor = PdfRgbColor.FromRgb24(0x991F26) }
                    : cell,
            },
    ],
    cancellationToken)
    .WithStyle(style, cancellationToken);

var creator = new PdfDocumentCreator(new() { Title = "Sales report", Language = "en-AU", Tagged = true });
var options = creator.CreateFlowOptions(PdfBundledFontFamily.Sans, PdfBundledFontFamily.Serif) with
{
    BodyColor = style.BodyTextColor,
    HeadingColor = style.HeaderBackground,
    PageNumbers = true,
};
PdfTextFlow.Add(creator, [new PdfFlowHeading(1, "November sales"), table], options, cancellationToken);

await using var destination = File.Create("sales.pdf");
await creator.SaveAsync(destination, cancellationToken);

record Sale(string Item, DateOnly Date, decimal? Amount);
```

Missing values leave cells empty. If you omit the format provider, numbers and dates use invariant culture. The report style supplies a shaded header, alternating row colours and horizontal rules. Cell overrides such as the credit's text colour take precedence. Use `with` on the preset to customise it.

Use `creator.AddFlow(blocks, cancellationToken)` if the default A4 page and fonts are enough, or `creator.ToArray()` for in-memory output. For your own fonts, embed them with `creator.EmbedFont` and pass the result as the body or heading font in `PdfFlowOptions`. Set `FallbackFonts` to supply additional glyph coverage.

## Headers, footers, page numbers, backgrounds and watermarks

Set `PageTemplate` on `PdfFlowOptions` and every page of the flow gets the same header, footer, background and watermark. You do not draw anything per page.

```csharp
var logo = creator.AddImageFile(await File.ReadAllBytesAsync("logo.png", cancellationToken), cancellationToken);
var brandRed = PdfRgbColor.FromRgb24(0xC8102E);
var rule = new PdfStroke(brandRed.Red, brandRed.Green, brandRed.Blue, 1f);

var template = new PdfPageTemplate
{
    Header = new([new PdfPageBandImage(logo), new PdfPageBandText("Quarterly report") { Alignment = PdfTableAlignment.Right }]) { Rule = rule },
    Footer = new([new PdfPageBandText("Page {page} of {pages}") { Alignment = PdfTableAlignment.Right }]) { Rule = rule },
    DifferentFirstPage = true,
    FirstPageBackground = new() { Color = brandRed },
    Background = new() { Bands = [new(PdfPageEdge.Top, 12f, brandRed)] },
    Watermark = PdfWatermark.FromText("DRAFT") with { Opacity = 0.15f, Angle = 45f },
};

var options = creator.CreateFlowOptions() with { PageTemplate = template, Outline = true };
PdfTextFlow.Add(creator, blocks, options, cancellationToken);
```

How each part behaves:

- **Header and footer.** A header sits at the top of the space inside the margins and a footer at the bottom. The body starts below the tallest header and ends above the tallest footer, so text never runs into them. Items with the same alignment sit side by side. `Rule` draws a line between the band and the body.
- **Full-width bands.** Set `Background` on a band to fill it from the left edge of the page to the right edge, whatever the margins. Set `BackgroundToEdge` to carry the fill to the top edge for a header or the bottom edge for a footer. Set `Inset` to move the items closer to the page edges than the margins.
- **Several lines.** A line break (`\n`, `\r\n` or `\r`) in `PdfPageBandText` starts a new line. The lines are stacked and centred in the band, and each line follows the item's alignment.
- **First page and even pages.** Set `DifferentFirstPage` to give the flow's first page its own header, footer and background (a `null` one means none). Set `DifferentOddAndEven` to give even pages their own header and footer.
- **Page fields.** `{page}` is the page number and `{pages}` the number of pages in the whole document. `{section-page}` and `{section-pages}` count within one `PdfTextFlow.Add` call. Fields are filled in when the document is saved, so the total is right even when later content adds pages. Set `FirstPageNumber` on a later flow to restart its numbering, for example for an appendix.
- **Background.** `Color` fills the whole page, `Bands` are strips flush with a page edge, and `Rectangles` use page coordinates. They ignore the margins and reach the page edge exactly. The page's media box is the page size and no bleed, trim or crop box is written. A printer that cannot print to the edge still leaves its own border.
- **Watermark.** Text or an image (`PdfWatermark.FromImage`), centred on the page unless you set `CenterX` and `CenterY`. Set `Opacity`, `Angle`, `Placement` (behind or in front of the content) and `Pages` (all, first, all but first, odd or even). It takes no space in the flow.
- **Drawing order.** Background, a watermark placed behind, the content, the header and footer, then a watermark placed in front.

In a tagged document, headers, footers, backgrounds and watermarks are artifacts, so a PDF/UA claim still holds. On a page you draw yourself with `BeginPage`, call `canvas.DrawBackground(...)` and `canvas.DrawWatermark(...)` to get the same results.

## Bookmarks from headings

Set `Outline = true` on `PdfFlowOptions` and each `PdfFlowHeading` adds a bookmark, nested by its level. Each bookmark jumps to where the heading landed after the text was laid out, so a heading pushed onto a later page still opens at the right place. Set `InOutline = false` to leave a heading out, or `OutlineTitle` to show shorter text in the bookmarks.

A section that starts with something other than a heading, such as a table styled as a section header, gets its bookmark from `PdfFlowBookmark`. Put it just before the block. It draws nothing, it points at where the next block starts, and it moves to the next page with that block. It is added even when `Outline` is off. Headings after it nest under it by level.

```csharp
PdfFlowBlock[] blocks =
[
    new PdfFlowHeading(1, "Cover") { InOutline = false },
    new PdfFlowHeading(1, "1. Executive summary of the quarter") { OutlineTitle = "Summary" },
    new PdfFlowParagraph("..."),
    new PdfFlowHeading(2, "Revenue"),
    new PdfFlowBookmark(2, "Regional results"),
    regionalTable,
];
```

## Heading colours and status badges

Each `PdfFlowHeading` can set its own `Color`, which wins over `HeadingColor` on the options. `Background` fills the heading's lines between the margins. `Badge` draws a short label in a filled box after the heading's last line. In a tagged document the fills are artifacts, and the badge's label is read as part of the heading.

```csharp
var green = PdfRgbColor.FromRgb24(0x2E7D32);
var red = PdfRgbColor.FromRgb24(0xC62828);
PdfFlowBlock[] checks =
[
    new PdfFlowHeading(2, "Accessibility") { Background = new(0.95f, 0.95f, 0.95f), Badge = new("PASS", green) },
    new PdfFlowHeading(2, "Fonts") { Color = red, Badge = new("FAIL", red) },
];
```

## Use your own brand font

Open your licensed TTF or OTF file and pass it to `CreateFlowOptions`. The library never ships or downloads a brand font: you supply the file.

```csharp
var regular = PdfFontSource.OpenOrThrow(await File.ReadAllBytesAsync("Brand-Regular.ttf", cancellationToken));
var bold = PdfFontSource.OpenOrThrow(await File.ReadAllBytesAsync("Brand-Bold.ttf", cancellationToken));
var options = creator.CreateFlowOptions(regular, bold);
```

- Body text uses the first font. Headings and table headers use the second.
- Each font is embedded and cut down to the glyphs used, so the PDF shows the same text on a computer that does not have the font. If the font's licence forbids subsetting, the whole font is embedded.
- If the licence forbids embedding, or the file is a variable font or holds only bitmaps, `PdfFontSource.Open` returns the reason in `Refusal` and `OpenOrThrow` throws a `PdfException` with that message.
- Characters the font does not have are drawn with the bundled sans-serif face of the same weight, so text never drops out.
- For a TrueType collection (`.ttc`) that holds several styles, `PdfFontSource.OpenStyle(file, bold: true, italic: false)` picks the matching face.
- Pass a font to `PdfPageBandText.Font` or `PdfWatermark.Font` to use it in headers, footers and watermarks too.

## Fonts, offline use and external data

The fonts that stand in for the 14 standard PDF fonts are embedded in the library assembly: Arimo (Helvetica, Arial), Tinos (Times), Cousine (Courier), Noto Sans Math (Symbol) and Noto Sans Symbols 2 (ZapfDingbats). Each is cut down to Latin, Greek, Cyrillic, Hebrew, Vietnamese, punctuation, currency, arrows, mathematical operators, box drawing and geometric shapes (the two symbol faces to the characters of Symbol and ZapfDingbats), and adds about 2 MB to the package. They are never downloaded. Creating documents, saving, PDF/A conversion and substituting a non-embedded standard font make no network request.

Create a document with bundled fonts, an image file, and flowed content:

```csharp
using HyperPdfLibrary.Creation;

var cancellationToken = CancellationToken.None;
var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
var logo = await File.ReadAllBytesAsync("logo.png", cancellationToken);
var image = creator.AddImageFile(logo, cancellationToken);

creator.AddFlow(
    [
        new PdfFlowHeading(1, "Report"),
        new PdfFlowRule(),
        new PdfFlowParagraph("Body text flowed across pages."),
        new PdfFlowImage(image, "Banner", 240f),
    ],
    cancellationToken);

await File.WriteAllBytesAsync("output.pdf", creator.ToArray(), cancellationToken);
```

Use `AddRaster` with a `PdfRasterImage` if you already have packed pixel data. See [the full example](src/examples/README.md) for creating a PDF and rendering its first page on the CPU.

For scripts outside the bundled font ranges, embed a font that covers those characters.

Creating a document never contacts the network. `PdfDocumentCreator`, `PdfBundledFonts` and font embedding have no network code, and the embedded fonts are inside the assembly. The font data setting below applies only when you open, read or render a page.

### CJK font data

Predefined CJK CMaps and CID-to-Unicode tables are external. A page needs them when it refers to a predefined CMap such as `90ms-RKSJ-H`, or when a non-embedded CJK font needs a Unicode table. The library generates requested assets from the PDF.js CMap pack and caches them under `HyperPdfLibrary/FontData/v3` in the local application data folder. For non-embedded CJK text, supply a system font through your font provider.

Set `PdfDrawingServices.FontDataMode` to choose what happens when that data is not cached:

- `PdfFontDataMode.OnDemand` (the default) downloads the missing data the first time a page needs it. A failed download throws from the asynchronous methods.
- `PdfFontDataMode.Offline` uses cached data without accessing the network. Call `GetMissingFontData()` for the list of missing files. Text extraction skips characters without the required mapping. To populate the cache, copy the listed files from another machine or read the document once in `OnDemand` mode.

Use `GetTextPageAsync`, `PrefetchPageAsync`, `PdfFontLoader.LoadAsync` or `RenderAsync` on first use to load missing font data. The synchronous APIs use cached resources. Documents with the same `PdfDrawingServices` share parsed font data in memory. Set `HYPERPDF_FONT_DATA` before first use to choose a different cache location.

Identity CMaps and fonts embedded in the PDF need no substitute font downloads. PDFs with complete embedded CMaps and ToUnicode mappings need no external CMap data.

## Compose from Markdown and SVG

`PdfMarkdown.Convert` turns Markdown into composition blocks: headings, paragraphs with links, lists, quotes, code and tables. Raw HTML is never interpreted; it is shown as text or dropped. Images come only from your `ResolveImage` callback, and remote images are refused unless you allow them. Anything it cannot convert is listed in `Diagnostics`. `PdfSvgImage.Parse` reads an SVG into vector paths that stay sharp at any size. It refuses DTDs and never fetches outside references.

```csharp
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;

var cancellationToken = CancellationToken.None;
var creator = new PdfDocumentCreator(new() { Title = "Notes", Language = "en", Tagged = true });
var styles = PdfStyleSheet.CreateDefault(PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Sans), 11f);
var markdown = PdfMarkdown.Convert(await File.ReadAllTextAsync("notes.md", cancellationToken), null, cancellationToken);
foreach (var diagnostic in markdown.Diagnostics)
{
    Console.WriteLine(diagnostic);
}

var logo = PdfSvgImage.Parse(await File.ReadAllTextAsync("logo.svg", cancellationToken));
PdfBlock[] blocks = [logo.ToBlock(), .. markdown.Blocks];
_ = await PdfComposer.ComposeAsync(creator, new(styles, [new PdfSection(blocks)]), null, cancellationToken);

await using var output = File.Create("notes.pdf");
await creator.SaveAsync(output, cancellationToken);
```

## Export structure, tables and text chunks

These read the document's tags, or infer the structure from the layout when it has none. Repeated headers and footers are left out.

```csharp
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;

var cancellationToken = CancellationToken.None;
using var document = await PdfDocumentReader.OpenAsync("report.pdf", password: null, cancellationToken);

// Headings, lists, links and tables as Markdown, HTML or versioned JSON.
await using (var markdown = File.CreateText("report.md"))
{
    await PdfSemanticExport.WriteMarkdownAsync(document, markdown, null, cancellationToken);
}

// Tables, with a table that runs over a page end joined into one.
var tables = PdfTableReader.Read(document, null, cancellationToken);
for (var i = 0; i < tables.Tables.Count; i++)
{
    await File.WriteAllTextAsync($"table-{i + 1}.csv", tables.Tables[i].ToCsv(), cancellationToken);
}

// Chunks for search or retrieval, each with its headings and the page and rectangle of every piece of text.
foreach (var chunk in PdfDocumentChunker.Chunk(document, new() { MaximumCharacters = 1500 }, cancellationToken))
{
    var source = chunk.Citations[0];
    Console.WriteLine($"{string.Join(" > ", chunk.Headings)} (page {source.PageIndex + 1}): {chunk.Text}");
}

// Pages that hold only scanned images get their words from your recogniser; that text is cited with PdfNodeOrigin.Ocr.
await foreach (var chunk in PdfDocumentChunker.ChunkAsync(document, RecognisePageAsync, null, cancellationToken))
{
    Console.WriteLine($"{chunk.Citations[0].Origin}: {chunk.Text}");
}
```

`RecognisePageAsync` is a `PdfPageRecogniser`: it gets a page index and returns that page's words with their boxes, or `null` when it finds none.

## Make scanned pages searchable

`PdfOcrOrchestrator.RecogniseAsync` finds the image regions on each page that hold no text yet, renders each one and passes it to your text recogniser. The library has no recognition engine of its own. Words below `MinimumConfidence`, and words already on the page, are reported and not kept. The kept words are written as an invisible text layer, so the page looks the same but can be searched and copied. Turned and cropped pages are handled: regions and words are on the page as shown.

```csharp
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TextLayer;
using HyperPdfLibrary.Writing;

var cancellationToken = CancellationToken.None;
var drawing = new PdfDrawingServices(new PdfRenderBackendRegistration().UseManaged());
using var document = await PdfDocumentReader.OpenWithAsync("scan.pdf", new PdfOpenOptions { DrawingServices = drawing }, cancellationToken);
using var renderer = new PdfPageRenderer(document);

var reports = await PdfOcrOrchestrator.RecogniseAsync(document, RecogniseAsync, new() { Renderer = renderer, MinimumConfidence = 0.6f }, cancellationToken);
foreach (var report in reports)
{
    Console.WriteLine($"page {report.PageIndex + 1}: {report.WordsWritten} words written, {report.LowConfidenceWords.Count} unsure");
}

await using var output = File.Create("scan-searchable.pdf");
PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default, output);

// Pass the region's premultiplied BGRA pixels to your recognition engine, and return each word with its box in those pixels.
static ValueTask<IReadOnlyList<PdfOcrWord>?> RecogniseAsync(PdfOcrRegion region, CancellationToken cancellationToken)
{
    IReadOnlyList<PdfOcrWord> words = [new("Invoice", new PdfViewerRect(12f, 8f, 96f, 30f), 0.97f)];
    return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(words);
}
```

## Find and replace text

`PdfTextSearchEditing.Plan` finds every match on a page, even across text objects and styles, and changes nothing. Each match says whether it can be replaced safely and why not if it cannot. Matches inside ligatures, over line ends, in right-to-left text or in tagged content are refused, and so is new text that would overlap the text after it, unless you choose to shrink or allow it. Text inside form objects is left alone unless you set `SearchForms`. Each drawing of a form then gets its own matches, and passing only the matches you want to `Apply` changes only those drawings. This is not redaction: the old text may still be in the file.

```csharp
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Writing;

var cancellationToken = CancellationToken.None;
using var document = await PdfDocumentReader.OpenAsync("report.pdf", password: null, cancellationToken);
var content = PdfDocumentPageContent.GetPageContent(document, 0);
var plan = PdfTextSearchEditing.Plan(content, "Draft", "Final", new() { Overflow = PdfTextOverflow.Shrink });
foreach (var match in plan.Matches)
{
    Console.WriteLine(match.CanApply ? $"replace '{match.Text}'" : $"skip '{match.Text}': {match.Reason}");
}

if (PdfTextSearchEditing.Apply(content, plan) > 0)
{
    PdfPageContentApplication.Apply(content);
    await using var output = File.Create("report-final.pdf");
    PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default, output);
}
```

## Rebuild a composition from a PDF

`PdfCompositionReader.Read` turns a document back into composition blocks you can change and compose again. It keeps the text and structure: headings, paragraphs with links, lists and tables. A paragraph or table that runs over a page end becomes one block. Fonts, colours and exact positions are not kept. Figures and form fields are listed in `Notes`, or you can give a `FigureFallback` that supplies a block for each figure.

```csharp
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;

var cancellationToken = CancellationToken.None;
using var document = await PdfDocumentReader.OpenAsync("report.pdf", password: null, cancellationToken);
var creator = new PdfDocumentCreator(new() { Title = "Report", Language = "en", Tagged = true });
var styles = PdfStyleSheet.CreateDefault(PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Sans), 11f);
var rebuilt = PdfCompositionReader.Read(document, styles, null, cancellationToken);
foreach (var note in rebuilt.Notes)
{
    Console.WriteLine($"page {note.PageIndex + 1}: {note.Message}");
}

_ = await PdfComposer.ComposeAsync(creator, rebuilt.Composition, null, cancellationToken);
await using var output = File.Create("report-rebuilt.pdf");
await creator.SaveAsync(output, cancellationToken);
```

## Compare two documents

`PdfDocumentComparison.CompareAsync` pairs the pages of two documents by their words, so an inserted, deleted or moved page leaves the other pages matched. For each pair it lists the changed words with their rectangles on both pages. Give both documents a renderer in the options to also find areas that look different, beyond a tolerance for antialiasing. Document information changes are listed on their own.

```csharp
using HyperPdfLibrary.Comparison;
using HyperPdfLibrary.Document;

var cancellationToken = CancellationToken.None;
using var before = await PdfDocumentReader.OpenAsync("report.pdf", password: null, cancellationToken);
using var after = await PdfDocumentReader.OpenAsync("report-rebuilt.pdf", password: null, cancellationToken);
var result = await PdfDocumentComparison.CompareAsync(before, after, null, cancellationToken);
foreach (var page in result.Pages)
{
    Console.WriteLine($"{page.BeforeIndex} -> {page.AfterIndex}: {page.Kind}");
    foreach (var change in page.TextChanges)
    {
        Console.WriteLine($"  {change.Kind}: '{change.BeforeText}' -> '{change.AfterText}'");
    }
}
```

## Build and test

Use the .NET 11 SDK to build both target frameworks.

```sh
dotnet build src/HyperPdfLibrary.slnx -c Release
dotnet test --solution src/HyperPdfLibrary.slnx -c Release
```

To report a bug, request a feature or submit a pull request, see the [contributor guide](CONTRIBUTING.md).

## Licence

HyperPdfLibrary is [MIT licensed](https://github.com/glennawatson/HyperPDFLibrary/blob/main/LICENSE). CJK mappings use the PDF.js binary CMap pack under Adobe’s BSD licence. The bundled fonts and their licences are listed in `Faces-LICENSE.txt` and `THIRD-PARTY-NOTICES.md`, which ship with the package.

See [GitHub releases](https://github.com/glennawatson/HyperPDFLibrary/releases) for version notes, source commits and NuGet downloads.
