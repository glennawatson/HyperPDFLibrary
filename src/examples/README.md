# Create a PDF and preview it on the CPU

[EndToEndExample.cs](EndToEndExample.cs) creates a tagged PDF using bundled fonts, an image made from RGB bytes, and a styled table built from records. It reopens the PDF, extracts its text, then renders its first page to PNG. No native drawing library is needed.

Run from the repository root:

```sh
dotnet run --project src/examples/HyperPdfLibrary.Examples.csproj -f net11.0 -- ./artifacts/example-output
```

The output directory contains `example.pdf` and `page-1.png`. Omit the directory to run the example without writing either file.

## Use it in your app

1. Use `PdfDocumentCreator` from `HyperPdfLibrary` to write the PDF. Pass encoded image bytes to `AddImageFile`, or pass packed raster pixels to `AddRaster` with their format and dimensions.
2. Use `PdfFlowTable.FromRecords` to map your data to columns. `PdfFlowTableStyle.Report` gives the table shaded headings, alternating row colours and horizontal rules.
3. Add `HyperPdfLibrary.Render.Managed` and configure drawing services with `UseManaged()`. Use `PdfPageRenderer.GetPixelSize` to size the page at your scale, then render into a buffer you own. A pixel takes four bytes in premultiplied BGRA order.
4. Pass the same buffer and stride to `PdfRasterFiles.EncodePremultipliedBgra` to write a PNG. Keep the memory until rendering and encoding finish. If your app already uses the `IPdfRenderTarget` interface, pass it a `ManagedRenderTarget` backed by your memory.
