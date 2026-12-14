// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a discarded recording keeps no images, paths, or graphics state changes.</summary>
public sealed class DiscardingContentDeviceFuzzTests
{
    /// <summary>Nested groups, marked content, clips and paint all leave an empty recording.</summary>
    [Test]
    public void DrawingLeavesNoRetainedResources() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Enum<PdfBlendMode>()).Sample(static (sample, evenOdd, blend) =>
        {
            var bounds = PdfRect.Create(0, 0, sample, 1);
            var paths = new PdfPathBuilder();
            paths.AddRect(bounds);
            var path = paths.Detach();
            var group = new GroupInfo(evenOdd, !evenOdd, sample / (float)byte.MaxValue, blend, null, bounds);
            using var image = new PostScriptImagesFuzzTests.SinglePixel(1, 1, sample, true);
            var state = new GraphicsState { Ctm = Matrix3x2.CreateTranslation(sample, 1) };
            var original = state;
            using var device = new DiscardingContentDevice();
            using var nested = device.CreatePictureDevice(bounds);
            Draw(device);
            Draw(nested);
            var collector = new PageColorantCollector();
            Draw(collector);
            using var collectorNested = collector.CreatePictureDevice(bounds);
            using var empty = device.Finish();
            using var child = nested.Finish();
            return empty.ApproximateBytesUsed == 0 && child.ApproximateBytesUsed == 0 && device.Weight.ToArray().Length == 0 && nested.Weight.ToArray().Length == 0
                && state == original && !device.RetainsPaths && !device.ReadsImagePixels && collector.Result().Length == 0;

            void Draw(IContentDevice target)
            {
                target.Save();
                target.BeginMarkedContent("Figure"u8, null);
                target.BeginGroup(group);
                target.Clip(path, evenOdd, state.Ctm);
                target.Fill(path, evenOdd, ref state);
                target.Stroke(path, ref state);
                target.DrawGlyph(default, ref state);
                target.DrawImage(image, evenOdd, !evenOdd, ref state);
                target.DrawImageArea(ref state);
                target.PaintShading(PostScriptShadingsFuzzTests.Parse("2", string.Empty), ref state);
                target.EndGroup(group);
                target.EndMarkedContent();
                target.Restore();
            }
        });
}
