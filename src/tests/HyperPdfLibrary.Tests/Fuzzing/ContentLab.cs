// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Opens <see cref="ContentLabDocument"/> and interprets content against its resources.</summary>
internal static class ContentLab
{
    /// <summary>The page width and height in points.</summary>
    private const float PageSize = 200;

    /// <summary>Opens the lab document with the Skia backend.</summary>
    /// <returns>The document.</returns>
    internal static PdfDocument OpenSkia() => SkiaTestRegistration.Open(ContentLabDocument.Bytes, null);

    /// <summary>Opens the lab document with the managed backend.</summary>
    /// <returns>The document.</returns>
    internal static PdfDocument OpenManaged() => ManagedTestRegistration.Open(ContentLabDocument.Bytes, null);

    /// <summary>Opens the lab document with no drawing backend.</summary>
    /// <returns>The document.</returns>
    internal static PdfDocument OpenBare() =>
        PdfDocumentReader.OpenWith(ContentLabDocument.Bytes, new PdfOpenOptions { DrawingServices = new(new PdfRenderBackendRegistration()) });

    /// <summary>Makes the output intent substitutes for all three device spaces that have a profile.</summary>
    /// <returns>The substitutes for DeviceGray.</returns>
    internal static OutputIntentColors GrayIntent()
    {
        var profile = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1)));
        var stream = new PdfStream(new(null), profile);
        return OutputIntentColors.Create([new PdfOutputIntent("GTS_PDFA1", null, null, null, null, 1, stream)]);
    }

    /// <summary>Makes the output intent substitute for DeviceCMYK.</summary>
    /// <returns>The substitutes.</returns>
    internal static OutputIntentColors CmykIntent()
    {
        var stream = new PdfStream(new(null), BlackPointCompensationTests.CmykProfile());
        return OutputIntentColors.Create([new PdfOutputIntent("GTS_PDFX", null, null, null, null, DeviceCmykColorSpace.ComponentCount, stream)]);
    }

    /// <summary>Makes a render cache set up as the options say.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The cache.</returns>
    internal static PdfRenderCache CreateCache(PdfDocument document, ContentLabOptions options)
    {
        var cache = new PdfRenderCache(document, options.OutputIntent ? CmykIntent() : null);
        cache.HideColorants(options.Hidden);
        cache.ProofColorant = options.Proof;
        cache.SimulateOverprint = options.SimulateOverprint;
        cache.Quality = PdfRenderQuality.Default with { AreaImageReduction = options.AreaReduction };
        return cache;
    }

    /// <summary>Interprets content as the page's own, and checks that everything opened was closed.</summary>
    /// <param name="cache">The document's caches.</param>
    /// <param name="content">The content, one byte per character.</param>
    /// <param name="options">The settings.</param>
    /// <param name="drawing">The backend that records when the document has none.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The calls the device was asked to make.</returns>
    /// <exception cref="InvalidOperationException">The interpreter or device was left with something open.</exception>
    internal static string[] Run(
        PdfRenderCache cache,
        string content,
        ContentLabOptions options,
        IPdfRenderBackend drawing,
        CancellationToken cancellationToken)
    {
        var document = cache.Document;
        var backend = document.DrawingServices.ConfiguredBackend ?? drawing;
        var inner = backend.CreatePictureDevice(PdfRect.Create(0, 0, PageSize, PageSize));
        using var device = options.Text ? new RecordingTextDevice(inner) : new RecordingContentDevice(inner, options.RetainsPaths, options.ReadsPixels);
        device.FailOn = options.FailOn;
        var collector = new PageColorantCollector();
        IContentDevice target = options.CollectorDevice ? collector : device;
        using var interpreter = ContentInterpreter.Rent(cache, target, 0, options.ImageScale, cancellationToken);
        interpreter.Printing = options.Printing;
        interpreter.ZoomClass = options.ZoomClass;
        interpreter.Colorants = options.Collect ? collector : null;
        interpreter.Depth = options.Depth;
        ContentExecution.RunPage(interpreter, PdfDocumentPages.GetPage(document, 0), Encoding.Latin1.GetBytes(content));
        _ = collector.Result();
        if (!device.IsBalanced || interpreter.Stack.Count != 0 || interpreter.Marked.Count != 0 || interpreter.Resources.Count != 0 || interpreter.Hidden != 0)
        {
            throw new InvalidOperationException($"{options.Name}: something was left open.");
        }

        return [.. device.Calls];
    }
}
