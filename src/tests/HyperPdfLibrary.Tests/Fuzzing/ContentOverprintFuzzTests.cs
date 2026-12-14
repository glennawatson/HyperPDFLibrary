// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between unspecified plates and ink that replaces the entire backdrop.</summary>
public sealed class ContentOverprintFuzzTests
{
    /// <summary>The most opaque alpha that still counts as translucent.</summary>
    private const float Translucent = 0.99F;

    /// <summary>The colour space family of several inks.</summary>
    private const string DeviceInks = "DeviceN";

    /// <summary>The case that names the colour space with an inline image's short key.</summary>
    private const string ShortKey = "short DeviceN";

    /// <summary>The four distinct process plates.</summary>
    private static readonly string[] ProcessInks = ["Cyan", "Magenta", "Yellow", "Black"];

    /// <summary>
    /// Only an unmasked spot image drawn with overprint on, the Normal blend and opaque paint multiplies. Every state,
    /// mask entry and colour space is paired; the alpha below one is random.
    /// </summary>
    [Test]
    public void SpotImagesMultiplyOnlyWhenOverprinting() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("overprinting", "unsimulated", "overprint off", "screen", "clear fill", "clear stroke")),
            Gen.Const(shape.Pick("none", "SMask", "Mask")),
            Gen.Const(shape.Pick("Separation", DeviceInks, "DeviceRGB", ShortKey, "stencil")),
            Gen.Float[0F, Translucent])).Sample(static (paint, mask, space, alpha) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var cache = PdfDocumentRendering.GetRenderCache(document);
            cache.SimulateOverprint = paint != "unsimulated";
            using var discarding = new DiscardingContentDevice();
            using var device = new RecordingContentDevice(discarding, true, true);
            using var interpreter = ContentInterpreter.Rent(cache, device, 0, CancellationToken.None);
            interpreter.State = new()
            {
                FillOverprint = paint != "overprint off",
                BlendMode = paint == "screen" ? PdfBlendMode.Screen : PdfBlendMode.Normal,
                FillAlpha = paint == "clear fill" ? alpha : 1,
                StrokeAlpha = paint == "clear stroke" ? alpha : 1,
            };

            var image = new PdfDictionary(document.Objects);
            var colors = new PdfArray(document.Objects, [PdfValue.FromName(document.Objects.Names.Intern(Encoding.ASCII.GetBytes(space == ShortKey ? DeviceInks : space)))]);
            image.Set(space == ShortKey ? KnownName.CS : KnownName.ColorSpace, PdfValue.FromArray(colors));
            if (mask != "none")
            {
                image.Set(mask == "SMask" ? KnownName.SMask : KnownName.Mask, PdfValue.FromInteger(0));
            }

            var multiplies = paint == "overprinting" && mask == "none" && space is "Separation" or DeviceInks or ShortKey;
            var spot = ContentXObjects.OverprintsImage(interpreter, image);
            using var pixel = new PostScriptImagesFuzzTests.SinglePixel(1, 1, 0, true);
            ContentXObjects.DrawDecodedImage(interpreter, pixel, space == "stencil", false, image);
            return spot == multiplies && device.Calls.Count == 1;
        });

    /// <summary>Repeated process names cannot substitute for an absent plate or cancel one that is present.</summary>
    [Test]
    public void DeviceNRequiresFourDistinctProcessInks() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Pick("Cyan", "Magenta", "Yellow", "Black", "Spot")))).Sample(static (mask, extra) =>
        {
            var names = ProcessInks.Where((_, i) => ((mask >> i) & 1) != 0).Append(extra).ToArray();
            return ContentOverprint.NamesAllProcess(names) == !ProcessInks.Except(names, StringComparer.Ordinal).Any() && !ContentOverprint.NamesAllProcess(null);
        });

    /// <summary>In OPM 1 multiply applies only to an enabled stroke or fill with a zero ink and the normal blend mode.</summary>
    [Test]
    public void PreviewRespectsPaintAndGraphicsState() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (mask, stroke, simulate, normal, active, nonzeroMode) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var cache = PdfDocumentRendering.GetRenderCache(document);
            cache.SimulateOverprint = simulate;
            using var device = new DiscardingContentDevice();
            using var interpreter = new ContentInterpreter(cache, device, 0, cancellationToken: CancellationToken.None);
            var components = ProcessInks.Select((_, i) => (float)((mask >> i) & 1)).ToArray();
            var ink = ColorState.Resolve(PdfColorSpace.DeviceCmyk, components);
            var state = new GraphicsState
            {
                Fill = ink,
                Stroke = ink,
                StrokeOverprint = stroke == active,
                FillOverprint = stroke != active,
                BlendMode = normal ? PdfBlendMode.Normal : PdfBlendMode.Screen,
                OverprintMode = nonzeroMode ? 1 : 0,
            };
            var multiplies = simulate && normal && active && nonzeroMode && components.Contains(0F);
            return ContentOverprint.BlendFor(interpreter, ref state, stroke) == (multiplies ? PdfBlendMode.Multiply : state.BlendMode);
        });
}
