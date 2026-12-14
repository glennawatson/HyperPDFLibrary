// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page group lifetime and operator boundaries when content is interpreted in slices.</summary>
public sealed class ContentExecutionFuzzTests
{
    /// <summary>The number of letters a sample byte is drawn from.</summary>
    private const int Letters = 26;

    /// <summary>The most top-level operators in a slice.</summary>
    private const int MaxOperators = 8;

    /// <summary>The same operators run once regardless of the slice size, including across graphics state saves.</summary>
    [Test]
    public void SliceSizeDoesNotChangeFinalStateOrGroupLifetime() =>
        Gen.Select(Gen.Byte, Gen.Int[1, MaxOperators], Gen.Bool, Gen.Bool).Sample(static (lineWidth, batch, transparency, knockout) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var page = PdfDocumentPages.GetPage(document, 0);
            var group = new PdfDictionary(document.Objects);
            group.Set(KnownName.S, PdfValue.FromName(transparency ? KnownName.Transparency : KnownName.XObject));
            group.Set(KnownName.K, PdfValue.FromBoolean(knockout));
            group.Set(KnownName.CS, PdfValue.FromName(KnownName.DeviceRGB));
            page.Dictionary.Set(KnownName.Group, PdfValue.FromDictionary(group));
            using var device = new DiscardingContentDevice();
            using var interpreter = new ContentInterpreter(PdfDocumentRendering.GetRenderCache(document), device, 0, cancellationToken: CancellationToken.None);
            ContentExecution.BeginPage(interpreter, page);
            var grouped = interpreter.PageGroup.HasValue;
            var input = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{lineWidth} w q /Artifact BMC 1 w EMC Q /Saturation ri"));
            var position = 0;
            var previous = -1;
            while (!ContentExecution.RunSlice(interpreter, input, ref position, batch))
            {
                if (position <= previous)
                {
                    return false;
                }

                previous = position;
            }

            ContentExecution.EndPage(interpreter);
            return grouped == (transparency && knockout) && interpreter.PageGroup is null && position == input.Length
                && MathF.Abs(interpreter.State.LineWidth - lineWidth) < float.Epsilon && interpreter.State.RenderingIntent == IccIntent.Saturation;
        });

    /// <summary>An inline image is reported by its area when nobody reads it, and painted as a shape under a locked colour.</summary>
    [Test]
    public void InlineImagesAreReportedByAreaWhenNobodyReadsThem() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(static (reads, locked, shade) =>
        {
            var options = new PdfOpenOptions { DrawingServices = ManagedTestRegistration.CreateServices() };
            using var document = PdfDocumentReader.OpenWith(TestPdf.Create(1), options);
            var cache = PdfDocumentRendering.GetRenderCache(document);
            using var discarding = new DiscardingContentDevice();
            using var device = new RecordingContentDevice(discarding, true, reads);
            using var interpreter = ContentInterpreter.Rent(cache, device, 0, CancellationToken.None);
            byte[] content = [.. "BI /W 1 /H 1 /CS /G /BPC 8 ID "u8, (byte)('a' + (shade % Letters)), .. " EI"u8];
            var pattern = new PdfStream(new(document.Objects), content);
            ContentExecution.RunPattern(interpreter, pattern, locked, 0);
            return device.Calls.Count == 1 && device.Calls[0] == (locked, reads) switch
            {
                (true, _) => "Fill",
                (false, true) => "DrawImage",
                _ => "DrawImageArea",
            };
        });

    /// <summary>On an uncoloured pattern, colour operators cannot replace the colour of its caller.</summary>
    [Test]
    public void PatternColourFollowsPaintType() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (channel, locked) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var cache = PdfDocumentRendering.GetRenderCache(document);
            using var device = new DiscardingContentDevice();
            using var interpreter = ContentInterpreter.Rent(cache, device, 0, CancellationToken.None);
            var pattern = new PdfStream(new(document.Objects), "1 0 0 rg 0 1 0 RG"u8.ToArray());
            ContentExecution.RunPattern(interpreter, pattern, locked, channel);
            return interpreter.State.Fill.Rgb == (locked ? channel : 0xFF0000U) && interpreter.State.Stroke.Rgb == (locked ? channel : 0x00FF00U)
                && interpreter.Resources.Count == 0 && interpreter.ColorLocked == locked;
        });
}
