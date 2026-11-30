# HyperPdfLibrary

A managed PDF engine for .NET 10 and .NET 11 on Linux, Windows and macOS. Read, search, create and edit PDFs with the core package. Add a drawing backend to render pages. The library supports trimming and Native AOT.

HyperPdfLibrary is the engine behind [Hyper PDF Viewer](https://github.com/glennawatson/HyperPDF).

## Install

```sh
dotnet add package HyperPdfLibrary
```

For page rendering, add [HyperPdfLibrary.Render.Skia](https://www.nuget.org/packages/HyperPdfLibrary.Render.Skia) or `HyperPdfLibrary.Render.Managed`. The managed backend runs on the CPU and needs no native drawing library.

## Open a document and read its text

```csharp
using HyperPdfLibrary.Document;

using var document = await PdfDocumentReader.OpenAsync("input.pdf", password: null, CancellationToken.None);
Console.WriteLine($"{document.PageCount} pages");
Console.WriteLine((await PdfDocumentText.GetTextPageAsync(document, 0, CancellationToken.None)).Text);
```

## Render a page

Pass drawing services when opening a document. The example uses the Skia backend. To use the managed backend, import `HyperPdfLibrary.Render.Managed` and call `UseManaged()` in place of `UseSkia()`. You can supply your own backend through the contracts in `HyperPdfLibrary.Drawing`. Documents keep the services selected at open, so separate engines can use different providers.

For image formats the library cannot decode, set `PdfRenderBackendRegistration.UnsupportedImageDecoder`. The callback receives the image stream and the render operation's cancellation token.

The renderer writes premultiplied BGRA pixels into a buffer you own. `Scale` is device pixels per PDF point.

```csharp
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;

var drawing = new PdfDrawingServices(new PdfRenderBackendRegistration().UseSkia());
using var document = await PdfDocumentReader.OpenWithAsync("input.pdf", new PdfOpenOptions { DrawingServices = drawing }, CancellationToken.None);

const float scale = 2f;
var page = PdfDocumentPages.GetPage(document, 0);
var width = (int)MathF.Ceiling(page.Width * scale);
var height = (int)MathF.Ceiling(page.Height * scale);
var pixels = new byte[width * height * 4];

using var renderer = new PdfPageRenderer(document);
await renderer.RenderAsync(new PdfTileRequest(0, scale, 0, 0, 0, PdfRenderFlags.Annotations), pixels, width, height, width * 4, CancellationToken.None);
```

A document can be used from many render threads at once.

## Fonts, offline use and external data

The fonts that stand in for the 14 standard PDF fonts are embedded in the library assembly: Arimo (Helvetica, Arial), Tinos (Times), Cousine (Courier), Noto Sans Math (Symbol) and Noto Sans Symbols 2 (ZapfDingbats). Each is cut down to Latin, Greek, Cyrillic, Hebrew, Vietnamese, punctuation, currency, arrows, mathematical operators, box drawing and geometric shapes (the two symbol faces to the characters of Symbol and ZapfDingbats), and adds about 2 MB to the package. They are never downloaded. Creating documents, saving, PDF/A conversion and substituting a non-embedded standard font make no network request.

Create a document with an embedded font, a SkiaSharp raster image, and flowed content:

```csharp
using HyperPdfLibrary.Creation;
using SkiaSharp;

var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
var font = creator.EmbedFont(PdfBundledFonts.Open(PdfBundledFontFamily.Sans, bold: false, italic: false).Source!);

using var bitmap = new SKBitmap(new SKImageInfo(240, 80, SKColorType.Bgra8888, SKAlphaType.Premul));
var raster = new PdfRasterImage(PdfRasterFormat.Bgra32, bitmap.Width, bitmap.Height, bitmap.Bytes);
var image = creator.AddRaster(raster, PdfImageOptions.Default, CancellationToken.None);

PdfTextFlow.Add(
    creator,
    [
        new PdfFlowHeading(1, "Report"),
        new PdfFlowRule(),
        new PdfFlowParagraph("Body text flowed across pages."),
        new PdfFlowImage(image, "Banner", 240f),
    ],
    new PdfFlowOptions(font),
    CancellationToken.None);

creator.Finish();
File.WriteAllBytes("output.pdf", creator.ToArray());
```

See [`src/examples`](https://github.com/glennawatson/HyperPDFLibrary/tree/main/src/examples) for a complete document creation and SkiaSharp rendering example.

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
