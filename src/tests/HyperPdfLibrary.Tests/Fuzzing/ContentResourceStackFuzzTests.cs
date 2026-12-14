// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks resource lookup when streams have no resources of their own, and a pattern already being drawn.</summary>
public sealed class ContentResourceStackFuzzTests
{
    /// <summary>The most snippets in one content stream.</summary>
    private const int MostLookups = 12;

    /// <summary>The most resource dictionaries stacked.</summary>
    private const int MostStreams = 4;

    /// <summary>The most names looked up.</summary>
    private const int MostNames = 16;

    /// <summary>The longest random word.</summary>
    private const int LongestWord = 6;

    /// <summary>The largest rectangle a generated pattern paints.</summary>
    private const int LargestSide = 20;

    /// <summary>The number of values tried.</summary>
    private const int Samples = 300;

    /// <summary>The snippets that look resources up.</summary>
    private static readonly string[] Lookups =
    [
        "/CsSpot cs 0.5 scn 0 0 5 5 re f", "/Sh sh", "/ImSep Do", "/FmIso Do", "BT /F1 8 Tf (a) Tj ET", "/Missing gs /Missing cs /Missing sh /Missing Do",
        "/OC /PHidden BDC EMC /OC /Missing BDC EMC", "/CsDuo CS 0.5 0.5 SCN 0 0 5 5 re S", "BI /W 1 /H 1 /CS /RGB /BPC 8 ID abc EI",
        "BI /W 1 /H 1 /BPC 8 ID x EI", "/SoftLum gs 0 0 5 5 re f", "/Alpha gs /FmKnock Do", "/ShGray sh", "/CsIdx cs 1 sc 0 0 5 5 re f",
    ];

    /// <summary>Device space names, their inline abbreviations and resource names.</summary>
    private static readonly string[] SpaceNames =
    [
        "DeviceGray", "G", "DeviceRGB", "RGB", "DeviceCMYK", "CMYK", "Pattern", "Missing", "CsSpot", "CsDuo", "CsEmpty", "CsLab",

        // Names the format knows for other things, on each side of the colour space names.
        "Shading", "LJ", "BC", "Color", "CalGray", "Lab", "DeviceN", "Alternate",
    ];

    /// <summary>A listed space name or a random word, which no resource is called.</summary>
    private static readonly Gen<string> Names = Gen.OneOf(
        Gen.Int[0, SpaceNames.Length - 1].Select(static index => SpaceNames[index]),
        Gen.Int[0, SpaceNames.Length - 1].Select(static index => SpaceNames[index]),
        Gen.Char['a', 'z'].Array[1, LongestWord].Select(static letters => new string(letters)));

    /// <summary>The resources of the streams being drawn, outermost first.</summary>
    private static readonly Gen<StreamResources[]> Stacks = Gen.Enum<StreamResources>().Array[0, MostStreams];

    /// <summary>What one stream being drawn has for resources.</summary>
    private enum StreamResources
    {
        /// <summary>The page's resources.</summary>
        Page = 0,

        /// <summary>None at all.</summary>
        None = 1,

        /// <summary>A dictionary without any category.</summary>
        Empty = 2,
    }

    /// <summary>Streams without resources are searched past, so content draws the same as long as the page's are on the stack.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void NamesAreFoundThroughStreamsWithoutResources(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[0, Lookups.Length - 1].Array[1, MostLookups], Stacks, Gen.Bool).Sample(
            (picked, stack, hide) =>
            {
                using var document = ContentLab.OpenSkia();
                var content = Encoding.Latin1.GetBytes(string.Join('\n', picked.Select(static index => Lookups[index])));
                var options = new ContentLabOptions("layers") { Collect = true, Hidden = hide ? ["Black"] : [] };
                var cache = ContentLab.CreateCache(document, options);
                var stacked = Run(cache, Build(document, stack), content, cancellationToken);
                var alone = Run(cache, Build(document, stack.Contains(StreamResources.Page) ? [StreamResources.Page] : []), content, cancellationToken);
                return stacked == alone;
            },
            iter: Samples,
            threads: 1);

    /// <summary>A tiling pattern that is already being drawn is not drawn inside itself.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void APatternBeingDrawnIsNotEnteredAgain(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.Bool, Gen.UInt).Sample(
            (width, height, uncoloured, colour) =>
            {
                using var document = ContentLab.OpenSkia();
                using var device = new RecordingContentDevice(document.DrawingServices.Backend.CreatePictureDevice(new(0, 0, 1, 1)), true, true);
                using var interpreter = ContentInterpreter.Rent(PdfDocumentRendering.GetRenderCache(document), device, 0, cancellationToken);
                var cell = string.Create(CultureInfo.InvariantCulture, $"0 0 {width} {height} re f");
                var pattern = new PdfStream(new(document.Objects), Encoding.ASCII.GetBytes(cell));
                var entered = interpreter.Nesting.TryEnter(pattern);
                ContentExecution.RunPattern(interpreter, pattern, uncoloured, colour);
                interpreter.Nesting.Leave();
                return entered && device.Calls.Count == 0 && interpreter.Resources.Count == 0;
            },
            iter: Samples,
            threads: 1);

    /// <summary>A colour space name selects its device space or a resource, and only a Separation or DeviceN resource is a spot space.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void ColourSpaceNamesResolve(CancellationToken cancellationToken) =>
        Gen.Select(Names.Array[0, MostNames], Stacks).Sample(
            (names, stack) =>
            {
                using var document = ContentLab.OpenSkia();
                using var device = new RecordingContentDevice(document.DrawingServices.Backend.CreatePictureDevice(new(0, 0, 1, 1)), true, true);
                using var interpreter = ContentInterpreter.Rent(PdfDocumentRendering.GetRenderCache(document), device, 0, cancellationToken);
                interpreter.State = new();
                interpreter.Resources.AddRange(Build(document, stack));
                var spots = 0;
                foreach (var name in names)
                {
                    var interned = document.Objects.Names.Intern(Encoding.ASCII.GetBytes(name));
                    _ = ContentColors.LookupColorSpace(interpreter, interned);
                    spots += ContentXObjects.IsSpotSpace(interpreter, PdfValue.FromName(interned)) ? 1 : 0;
                }

                var page = stack.Contains(StreamResources.Page);
                var spot = document.Objects.Names.Intern("CsSpot"u8);
                var found = ContentMarked.FindResourceRaw(interpreter, KnownName.ColorSpace, spot).IsNull != page
                    && ContentMarked.FindResourceRaw(interpreter, KnownName.Font, spot).IsNull;

                interpreter.Resources.Clear();
                return found && spots == (page ? names.Count(static name => name is "CsSpot" or "CsDuo") : 0)
                    && !ContentXObjects.IsSpotSpace(interpreter, default);
            },
            iter: Samples,
            threads: 1);

    /// <summary>A tiling pattern paints below the drawing depth limit and gives nothing at or past it.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void PatternsStopAtTheDrawingDepth(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Range(-1, 1)), Gen.Int[1, MostNames])).Sample(
            (past, size) =>
            {
                using var document = ContentLab.OpenSkia();
                using var device = new RecordingContentDevice(document.DrawingServices.Backend.CreatePictureDevice(new(0, 0, 1, 1)), true, true);
                using var interpreter = ContentInterpreter.Rent(PdfDocumentRendering.GetRenderCache(document), device, 0, cancellationToken);
                var cell = new PdfDictionary(document.Objects);
                var box = PdfArray.FromNumbers(document.Objects, [0, 0, size, size]);
                cell.Set(KnownName.PatternType, PdfValue.FromInteger(1));
                cell.Set(KnownName.BBox, PdfValue.FromArray(box));
                cell.Set(KnownName.XStep, PdfValue.FromInteger(size));
                cell.Set(KnownName.YStep, PdfValue.FromInteger(size));
                var name = document.Objects.Names.Intern("Cell"u8);
                var patterns = new PdfDictionary(document.Objects);
                patterns.Set(name, PdfValue.FromStream(new(cell, [.. "0 0 1 1 re f"u8])));
                var resources = new PdfDictionary(document.Objects);
                resources.Set(KnownName.Pattern, PdfValue.FromDictionary(patterns));
                interpreter.State = new();
                interpreter.Resources.Add(resources);
                interpreter.Depth = PdfLimits.MaxDrawDepth + past;
                var paint = ContentColors.CreatePatternPaint(interpreter, name, 0);
                interpreter.Depth = 0;
                interpreter.Resources.Clear();
                return paint is null == past >= 0;
            },
            threads: 1);

    /// <summary>A colour space array is a spot space only when its family is Separation or DeviceN.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void ColourSpaceArraysNameTheirFamily(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick(string.Empty, "Separation", "DeviceN", "ICCBased", "CalRGB", "Indexed"))).Sample(
            family =>
            {
                using var document = ContentLab.OpenSkia();
                using var device = new RecordingContentDevice(document.DrawingServices.Backend.CreatePictureDevice(new(0, 0, 1, 1)), true, true);
                using var interpreter = ContentInterpreter.Rent(PdfDocumentRendering.GetRenderCache(document), device, 0, cancellationToken);
                PdfValue[] items = family.Length == 0 ? [] : [PdfValue.FromName(document.Objects.Names.Intern(Encoding.ASCII.GetBytes(family)))];
                var space = PdfValue.FromArray(new(document.Objects, items));
                return ContentXObjects.IsSpotSpace(interpreter, space) == family is "Separation" or "DeviceN";
            },
            iter: Samples,
            threads: 1);

    /// <summary>Builds the resource stack of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="stack">What each stream has.</param>
    /// <returns>The stack.</returns>
    private static PdfDictionary?[] Build(PdfDocument document, StreamResources[] stack)
    {
        var page = PdfDocumentPages.GetPage(document, 0).Resources;
        return [.. stack.Select(stream => stream switch
        {
            StreamResources.Page => page,
            StreamResources.Empty => new(document.Objects),
            _ => null,
        })];
    }

    /// <summary>Runs content with a resource stack and counts the device calls.</summary>
    /// <param name="cache">The caches.</param>
    /// <param name="resources">The resource stack, outermost first.</param>
    /// <param name="content">The content.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The calls made.</returns>
    private static int Run(PdfRenderCache cache, PdfDictionary?[] resources, byte[] content, CancellationToken cancellationToken)
    {
        using var device = new RecordingContentDevice(cache.Document.DrawingServices.Backend.CreatePictureDevice(new(0, 0, 1, 1)), true, true);
        using var interpreter = ContentInterpreter.Rent(cache, device, 0, cancellationToken);
        interpreter.State = new();
        interpreter.Resources.AddRange(resources);
        ContentExecution.Execute(interpreter, content);
        interpreter.Resources.Clear();
        return device.Calls.Count;
    }
}
