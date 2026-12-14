// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Tests.Raster;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks drawing registrations, per-host cache ownership and lookup from document dictionaries.</summary>
public sealed class PdfDrawingServicesFuzzTests
{
    /// <summary>Each registration owns its caches; a detached dictionary never acquires the document's services.</summary>
    [Test]
    public void HostCachesStayWithTheirRegistration() => Gen.Enum<PdfFontDataMode>().Sample(static mode =>
    {
        var scratch = new ScratchPools();
        var backend = new ManagedRenderBackend();
        var registration = new PdfRenderBackendRegistration { Backend = backend, UnsupportedImageDecoder = static (_, _) => null };
        var services = new PdfDrawingServices(registration) { FontDataMode = mode, SharedScratchPools = scratch };
        var other = new PdfDrawingServices(registration);
        var options = services.PasswordlessOpenOptions;
        return services.FontDataMode == mode && ReferenceEquals(backend, services.Backend) && ReferenceEquals(scratch, services.SharedScratchPools)
            && ReferenceEquals(registration.UnsupportedImageDecoder, services.UnsupportedImageDecoder) && services.Images is null && services.Fonts is null
            && ReferenceEquals(options, services.PasswordlessOpenOptions) && ReferenceEquals(options.DrawingServices, services)
            && services.GetMissingFontData().Length == 0 && services.FontResourceGeneration == 0
            && ReferenceEquals(services.FontMatcher, services.FontMatcher) && ReferenceEquals(services.FontResources, services.FontResources)
            && services.FontResourceGeneration == 0 && services.GetMissingFontData().Length == 0
            && ReferenceEquals(services.Optimization, services.Optimization) && ReferenceEquals(services.Profiles, services.Profiles)
            && ReferenceEquals(services.ProgressiveRecordings, services.ProgressiveRecordings) && ReferenceEquals(services.Interpreters, services.Interpreters)
            && ReferenceEquals(services.PageClips, services.PageClips) && ReferenceEquals(services.TextBuildStates, services.TextBuildStates)
            && ReferenceEquals(services.MarkedContentRecorders, services.MarkedContentRecorders) && !ReferenceEquals(services.Profiles, other.Profiles);
    });

    /// <summary>Lookups use the services on the owning context and fall back to unconfigured services without one.</summary>
    [Test]
    public void DictionaryServicesComeFromItsContext() => Gen.Byte.Sample(static shade =>
    {
        using var document = SkiaTestRegistration.Open(RasterPdfs.Page($"% {shade:X2}", RasterPdfs.CcittEntries), null);
        var dictionary = new PdfDictionary(document.Objects);
        var services = PdfDrawingServices.For(dictionary);
        document.Objects.Context = null;
        return services.ConfiguredBackend is not null && HasNoBackend(PdfDrawingServices.For(dictionary)) && HasNoBackend(PdfDrawingServices.For(new(null)));
    });

    /// <summary>Backends implementing only the original recorder still accept a style and use device recordings.</summary>
    [Test]
    public void BasicBackendAcceptsStyledRecording() => Gen.Byte.Sample(static side =>
    {
        using var gate = new ManualResetEventSlim();
        using var entered = new SemaphoreSlim(0);
        var backend = new PagePicturesRecordingStallTests.GateBackend(new ManagedRenderBackend(), gate, entered);
        return CheckBasicBackend(backend, side);
    });

    /// <summary>Calls the optional operations through the backend contract.</summary>
    /// <param name="backend">A backend that inherits the defaults.</param>
    /// <param name="side">The generated recording extent.</param>
    /// <returns>Whether the defaults supported recording.</returns>
    private static bool CheckBasicBackend(IPdfRenderBackend backend, int side)
    {
        using var recorder = backend.CreatePictureDevice(PdfRect.Create(0, 0, side + 1, side + 1), default);
        using var picture = recorder.Finish();
        using var face = PdfDrawingServicesTests.CreateFace(side);
        return backend.RecordsForDevice && picture.ApproximateBytesUsed >= 0 && face.GetTable("GSUB").IsEmpty;
    }

    /// <summary>Checks the public error when no backend was registered.</summary>
    /// <param name="services">The unconfigured services.</param>
    /// <returns>Whether the missing backend was reported.</returns>
    private static bool HasNoBackend(PdfDrawingServices services)
    {
        try
        {
            _ = services.Backend;
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }
}
