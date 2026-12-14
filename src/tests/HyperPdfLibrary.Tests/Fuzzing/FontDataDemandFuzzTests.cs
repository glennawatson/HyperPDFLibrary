// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font demand through forms, tiling patterns, soft masks, Type 3 charprocs and annotation appearances.</summary>
public sealed class FontDataDemandFuzzTests
{
    /// <summary>A generated resource graph selects precisely the named fonts, sharing repeated objects and ignoring image bytes.</summary>
    /// <param name="cancellationToken">Cancels content traversal and prefetch.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OnlySelectedResourcesArePrepared(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(async (seed, painted, annotated) =>
    {
        var pdf = new RenderTestPdf(seed + 1, 1);
        const string normal = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";
        var normalId = pdf.AddObject(normal);
        var nested = pdf.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "/F 1 Tf");
        var glyph = pdf.AddStream(string.Empty, "/Missing gs /F 1 Tf");
        var image = pdf.AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1", "/Unused 1 Tf");
        var type = pdf.AddObject(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Font /Subtype /Type3 /CharProcs << /A {glyph} 0 R /B null >> >>"));
        pdf.Resources = string.Create(CultureInfo.InvariantCulture, $"""
            /Font << /F {normalId} 0 R /T {type} 0 R /Unused {normal} >>
            /XObject << /Form {nested} 0 R /Image {image} 0 R >> /Pattern << /P {nested} 0 R >>
            /ExtGState << /Empty << >> /S << /SMask << /G {nested} 0 R >> /Font [{normalId} 0 R 1] >> >>
            """);
        pdf.Content = painted ? "/T 1 Tf /T 1 Tf /Form Do /P scn /P SCN /S gs /Image Do" : "/Image Do /Empty gs";
        if (annotated)
        {
            pdf.PageEntries = string.Create(CultureInfo.InvariantCulture, $"""
                /Annots [null << /Subtype /Text >> << /Subtype /Widget /DA (/F 1 Tf) >>
                << /Subtype /FreeText /DA () >> << /Subtype /Square /AP << /N {nested} 0 R >> >>]
                """);
        }

        using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
        var page = PdfDocumentPages.GetPage(document, 0);
        if ((seed & 1) != 0)
        {
            var form = new PdfDictionary(document.Objects);
            form.Add(KnownName.DR, PdfValue.FromDictionary(page.Resources!));
            document.Objects.Catalog.Set(KnownName.AcroForm, PdfValue.FromDictionary(form));
        }

        var fonts = FontDataDemand.Collect(page, cancellationToken);
        if (painted)
        {
            try
            {
                _ = FontDataDemand.CollectWithinLimit(page, 0, cancellationToken);
                return false;
            }
            catch (InvalidDataException)
            {
                // A zero-stream budget allows page content but not the selected form.
            }
        }

        var all = page.Resources!.GetDictionary(KnownName.Font)!;
        var names = document.Objects.Names;
        if (fonts.Contains(all.GetDictionary(names.Intern("Unused"))!) || fonts.Contains(all.GetDictionary(names.Intern("F"))!) != (painted || annotated)
            || fonts.Contains(all.GetDictionary(names.Intern("T"))!) != painted)
        {
            return false;
        }

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await FontDataPrefetcher.WaitForPreparationAsync(document, page, Task.FromCanceled(cancelled.Token), cancelled.Token, cancellationToken);
        await FontDataPrefetcher.PrepareAsync(document, page, cancellationToken);
        return document.State.FontPreparations!.TryGetValue(page, out var state) && state.Ready;
    });
}
