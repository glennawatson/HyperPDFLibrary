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
