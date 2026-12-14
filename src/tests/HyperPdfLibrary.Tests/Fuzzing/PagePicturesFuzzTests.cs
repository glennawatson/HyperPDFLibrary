// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks paused recordings, separate print pictures and the images kept by a cached page.</summary>
public sealed class PagePicturesFuzzTests
{
    /// <summary>A change to any selection field prevents picture reuse.</summary>
    [Test]
    public void ReuseRequiresAllSettings() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (id, printing) =>
    {
        var device = Matrix3x2.CreateTranslation(id, 1);
        var entry = new PagePictures(id, id, printing, id, id, id) { Device = device };
        return entry.Serves(id, id, printing, id, id, device) && !entry.Serves(-1, id, printing, id, id, device)
            && !entry.Serves(id, -1, printing, id, id, device) && !entry.Serves(id, id, !printing, id, id, device)
            && !entry.Serves(id, id, printing, -1, id, device) && !entry.Serves(id, id, printing, id, -1, device)
            && !entry.Serves(id, id, printing, id, id, null);
    });

    /// <summary>Cancelling a paused picture discards it; finishing a partial picture reuses it only for the same print mode.</summary>
    [Test]
    public void CancelledAndSwitchedRecordings() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (gray, print) =>
    {
        var pdf = new RenderTestPdf(1, 1);
        var image = pdf.AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", [gray]);
        pdf.Resources = $"/XObject << /Im {image} 0 R >>";
        var operators = string.Concat(Enumerable.Repeat("q Q ", ProgressiveRecording.SliceOperators + gray + 1));
        pdf.Content = $"{operators}/Im Do";
        using var doc = SkiaTestRegistration.Open(pdf.ToBytes(), null);
        var page = PdfDocumentPages.GetPage(doc, 0);
        var cache = PdfDocumentRendering.GetRenderCache(doc);
        var entry = new PagePictures(0, 0);
        entry.Acquire();
        if (entry.ContinueContent(cache, page, print, static () => true, CancellationToken.None) != PdfRenderStatus.Paused
            || entry.ContinueContent(cache, page, print, null, new(true)) != PdfRenderStatus.Cancelled || entry.Recordings != 0)
        {
            return false;
        }

        _ = entry.ContinueContent(cache, page, print, static () => true, CancellationToken.None);
        _ = entry.ContinueContent(cache, page, !print, static () => true, CancellationToken.None);
        var first = entry.GetContent(cache, page, print);
        var second = entry.GetContent(cache, page, !print);
        var screen = entry.GetAnnotations(cache, page, false);
        var hardcopy = entry.GetAnnotations(cache, page, true);
        var shared = first == entry.GetContent(cache, page, print) && second != first && entry.Images.Length > 1
            && screen == entry.GetAnnotations(cache, page, false) && hardcopy == entry.GetAnnotations(cache, page, true);
        entry.Retire();
        var held = entry.HeldBytes;
        entry.Release();
        return shared && held > 0 && entry.HeldBytes == 0 && entry.Images.Length == 0;
    });

    /// <summary>A failure while beginning or running a recording releases all partially acquired resources.</summary>
    [Test]
    public void FailedRecordingsCanBeReused() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, print) =>
    {
        var pdf = new RenderTestPdf(seed + 1, 1) { Content = "/Im Do" };
        var image = pdf.AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", "not a jpeg");
        pdf.Resources = $"/XObject << /Im {image} 0 R >>";
        var bytes = pdf.ToBytes();
        var absent = new PdfDrawingServices(new());
        using var empty = PdfDocumentReader.OpenWith(bytes, absent.PasswordlessOpenOptions);
        var page = PdfDocumentPages.GetPage(empty, 0);
        var cache = new PdfRenderCache(empty);
        try
        {
            using var unused = ProgressiveRecording.Start(cache, page, print, default, CancellationToken.None);
            return false;
        }
        catch (InvalidOperationException)
        {
            var returned = absent.ProgressiveRecordings.Take();
            if (returned is null)
            {
                return false;
            }

            returned.Dispose();
        }

        var stop = true;
        var registration = new PdfRenderBackendRegistration().UseManaged();
        var services = new PdfDrawingServices(registration with { UnsupportedImageDecoder = (_, token) => stop ? throw new OperationCanceledException(token) : null });
        using var doc = PdfDocumentReader.OpenWith(bytes, services.PasswordlessOpenOptions);
        page = PdfDocumentPages.GetPage(doc, 0);
        cache = new(doc);
        var pictures = new PagePictures(0, seed);
        try
        {
            _ = pictures.ContinueContent(cache, page, print, null, CancellationToken.None);
            return false;
        }
        catch (OperationCanceledException)
        {
            stop = false;
        }

        var finished = pictures.ContinueContent(cache, page, print, null, CancellationToken.None);
        pictures.Retire();
        return finished == PdfRenderStatus.Done && pictures.Recordings == 1;
    });
}
