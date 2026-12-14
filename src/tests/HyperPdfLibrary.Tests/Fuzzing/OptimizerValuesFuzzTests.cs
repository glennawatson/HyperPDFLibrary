// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using CsCheck;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the optimiser's small values and helpers.</summary>
public sealed class OptimizerValuesFuzzTests
{
    /// <summary>The side of a generated text page.</summary>
    private const int Side = 128;

    /// <summary>The scale of the text on a generated page.</summary>
    private const int Scale = 2;

    /// <summary>The quality of a test JPEG.</summary>
    private const int Quality = 90;

    /// <summary>The channels of a device colour space with three components.</summary>
    private const int Rgb = 3;

    /// <summary>The kinds of drawing call that draw no text.</summary>
    private const int DrawingCalls = 7;

    /// <summary>Progress is a share of the whole, and a size ratio of an empty file is one.</summary>
    [Test]
    public void FractionsStayInRange() =>
        Gen.Select(Gen.Int[-Side, Side], Gen.Int[-Side, Side], Gen.Long[0, Side]).Sample(static (completed, total, bytes) =>
        {
            var progress = new PdfOptimizeProgress(PdfOptimizePhase.Writing, completed, total, bytes);
            var report = new PdfOptimizeReport(bytes, Side, PdfOptimizeMode.Rewritten, [], [], [], []);
            return progress.Fraction is >= 0 and <= 1 && report.SizeRatio > 0 && (bytes > 0 || Math.Abs(report.SizeRatio - 1) < double.Epsilon);
        });

    /// <summary>An image is a skip only when it is left alone with a reason, and a colour space array of numbers has no channels.</summary>
    [Test]
    public void EmptyAndRecodedValuesAreRecognised() =>
        Gen.Select(Gen.Bool, Gen.String, Gen.Int.Array[0, Scale * Scale]).Sample(
            static (replaced, note, numbers) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                var dictionary = new PdfDictionary(document.Objects);
                dictionary.Set(KnownName.ColorSpace, PdfValue.FromArray(new(document.Objects, [.. numbers.Select(static number => PdfValue.FromInteger(number))])));
                var outcome = ImageOutcome.Unchanged with { Stream = replaced ? new(dictionary, []) : null, Note = note };
                return outcome.IsSkip == (!replaced && note.Length > 0) && ImageColor.LossyComponents(dictionary) == 0;
            });

    /// <summary>Device colour space names have one or three channels, other names none, and a font of no tables is only a header.</summary>
    [Test]
    public void ColourNamesAndEmptyFontsAreHandled() =>
        Gen.Select(Gen.Enum<KnownName>(), Gen.Char.AlphaNumeric.Array[1, Scale * Scale * Scale], Gen.UInt, Gen.Int[0, Scale]).Sample(
            static (known, letters, version, tables) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                var grey = new PdfName[] { KnownName.DeviceGray, KnownName.G };
                var colour = new PdfName[] { KnownName.DeviceRGB, KnownName.RGB };
                PdfName[] names = [.. grey, .. colour, known, document.Objects.Names.Intern(Encoding.ASCII.GetBytes($"Unheard{new string(letters)}"))];
                var matches = Array.TrueForAll(names, name =>
                {
                    var dictionary = new PdfDictionary(document.Objects);
                    dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(name));
                    var rgb = colour.Contains(name) ? Rgb : 0;
                    return ImageColor.LossyComponents(dictionary) == (grey.Contains(name) ? 1 : rgb);
                });
                var entries = Enumerable.Range(0, tables).Select(static index => new SfntEntry((uint)index, new byte[Scale])).ToArray();
                var font = SfntWriter.Write(version, entries, 0, 0, 0);
                return matches && BinaryPrimitives.ReadUInt32BigEndian(font) == version && BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(sizeof(uint))) == tables;
            });

    /// <summary>Cancelling stops a JPEG decode rather than refusing the image.</summary>
    [Test]
    public void CancelledJpegDecodesStop() =>
        Gen.Select(Gen.Int[Scale, Side], Gen.Int[Scale, Side], Gen.Byte).Sample(
            static (width, height, level) =>
            {
                var writer = new ArrayBufferWriter<byte>();
                var pixels = new byte[width * height];
                pixels.AsSpan().Fill(level);
                ImagePixels.EncodeJpeg(pixels, new(width, height, 1), new(Quality, 0), JpegChromaSubsampling.Yuv444, writer, CancellationToken.None);
                try
                {
                    _ = Decodes(writer.WrittenSpan.ToArray(), new(true));
                    return false;
                }
                catch (OperationCanceledException)
                {
                    return true;
                }
            },
            iter: Side);

    /// <summary>A lossy JBIG2 coding that is smaller than the lossless one is still refused when it misses the limit.</summary>
    [Test]
    public void CodingsOverTheLimitAreRefused() =>
        Gen.Select(Gen.Int[1, Side], Gen.Int[0, Side]).Sample(
            static (seed, stray) =>
            {
                var rows = BilevelTestPages.Text(new(Side, Side), new(Scale, seed, stray));
                return BilevelJbig2.Choose(rows, Side, Side, PdfJbig2Mode.Lossy, 1, CancellationToken.None) is null
                    && BilevelJbig2.Choose(rows, Side, Side, PdfJbig2Mode.Lossy, long.MaxValue, CancellationToken.None) is not null;
            },
            iter: Scale * Side);

    /// <summary>A font usage device ignores everything but glyphs, and can be given back twice.</summary>
    [Test]
    public void DrawingOtherThanTextIsIgnored() =>
        Gen.Shuffle(Enumerable.Range(0, DrawingCalls).ToArray()).Sample(static calls =>
        {
            var resources = new OptimizerResources();
            var device = FontUsageDevice.Rent(resources);
            var state = default(GraphicsState);
            var pictures = true;
            foreach (var call in calls)
            {
                pictures &= Draw(device, call, ref state);
            }

            var used = device.Codes.Count;
            device.Dispose();
            device.Dispose();
            return pictures && used == 0;
        });

    /// <summary>A font plan can be given back twice, and one that grew very large is not kept.</summary>
    [Test]
    public void LargeFontPlansAreNotKept() =>
        Gen.Select(Gen.Int[0, Side], Gen.Bool).Sample(
            static (extra, large) =>
            {
                var resources = new OptimizerResources();
                var state = FontPlanState.Rent(resources);
                var programs = large ? ushort.MaxValue + extra : extra;
                for (var program = 0; program < programs; program++)
                {
                    state.Programs[program] = [];
                }

                state.Dispose();
                state.Dispose();
                using var next = FontPlanState.Rent(resources);
                return ReferenceEquals(state, next) != large;
            },
            iter: Side / Scale);

    /// <summary>A document with nothing on its pages gets no structure tree, whether its page is indirect or not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task BlankPagesAreNotTagged() =>
        Gen.Select(Gen.Bool, Gen.Bool).SampleAsync(
            static (direct, drawn) =>
            {
                var page = drawn
                    ? "<< /Type /Page /Parent 2 0 R /Resources << >> /Contents 4 0 R >>"
                    : "<< /Type /Page /Parent 2 0 R >>";
                var file = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    $"<< /Type /Pages /Count 1 /Kids [{(direct ? page : "3 0 R")}] /MediaBox [0 0 100 100] >>",
                    page,
                    MiniPdf.Stream(string.Empty, "0 0 m 10 10 l S"));
                using var document = PdfDocumentReader.Open(file, null);
                PdfDocumentPageOperations.MakePagesIndirect(document);
                var report = new OptimizeReportBuilder();
                InferredTagger.Run(document, PdfOptimizeOptions.Smaller, report, document.Objects.ScratchPools, CancellationToken.None);
                return Task.FromResult(document.PageCount == 1 && PdfDocumentPages.GetPage(document, 0).Id.IsValid);
            },
            iter: Scale * Scale * Scale * Scale);

    /// <summary>Makes one call that draws no text, and asks for a picture device.</summary>
    /// <param name="device">The device.</param>
    /// <param name="call">Which call.</param>
    /// <param name="state">The graphics state.</param>
    /// <returns>Whether a picture device was given.</returns>
    private static bool Draw(FontUsageDevice device, int call, ref GraphicsState state)
    {
        switch (call)
        {
            case 0:
            {
                device.BeginTextObject();
                break;
            }

            case 1:
            {
                device.Save();
                device.Restore();
                break;
            }

            default:
            {
                Paint(device, call, ref state);
                break;
            }
        }

        return device.CreatePictureDevice(default) is not null;
    }

    /// <summary>Makes one painting or grouping call.</summary>
    /// <param name="device">The device.</param>
    /// <param name="call">Which call.</param>
    /// <param name="state">The graphics state.</param>
    private static void Paint(FontUsageDevice device, int call, ref GraphicsState state)
    {
        switch (call - Scale)
        {
            case 0:
            {
                device.Fill(null!, false, ref state);
                device.Stroke(null!, ref state);
                break;
            }

            case 1:
            {
                device.Clip(null!, false, Matrix3x2.Identity);
                device.DrawImage(null!, false, false, ref state);
                break;
            }

            case Scale:
            {
                device.PaintShading(null!, ref state);
                break;
            }

            case Scale + 1:
            {
                device.BeginGroup(default);
                device.EndGroup(default);
                break;
            }

            default:
            {
                device.BeginMarkedContent([], null);
                device.EndMarkedContent();
                break;
            }
        }
    }

    /// <summary>Decodes a grey JPEG.</summary>
    /// <param name="jpeg">The encoded image.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether it decoded.</returns>
    private static bool Decodes(byte[] jpeg, CancellationToken cancellationToken)
    {
        var output = default(PooledBuffer);
        try
        {
            return ImagePixels.TryDecodeJpeg(jpeg, 1, ref output, out _, cancellationToken);
        }
        finally
        {
            output.Dispose();
        }
    }
}
