// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which clipping paths move with an object, and how their transformed geometry is written.</summary>
public sealed class PdfPageContentClipWriterFuzzTests
{
    /// <summary>A dimension large enough that a small shear visibly changes a corner.</summary>
    private const float LongSide = 100_000_000;

    /// <summary>The small off-axis matrix component used with the long side.</summary>
    private const float Shear = 0.0000001F;

    /// <summary>Clips stay in place outside their byte range, under a singular matrix, and when another object still uses them.</summary>
    [Test]
    public void OnlyExclusiveClipsInTheGapMove() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (shared, singular, odd, distance) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var state = new PdfPageContent(doc, null, null, null, Matrix3x2.Identity, " a b tail"u8.ToArray(), 0);
            const int end = 4;
            var path = new PdfClipPath([new(PdfPathSegmentKind.MoveTo, 0, 0, 0, 0, 0, 0)], singular ? default : Matrix3x2.Identity, odd, default);
            var parent = new ClipNode(null, path, default, new(0, 1));
            var after = new ClipNode(parent, path, default, new(end, state.Source.Length));
            var empty = new ClipNode(after, path, default, default);
            var clip = new ClipNode(empty, path, default, new(1, end));
            var item = new PdfPathObject { Source = new(end, state.Source.Length), ClipChain = clip };
            state.ObjectItems.Add(item);
            state.ObjectItems.Add(new PdfPathObject { ClipChain = shared ? clip : parent });
            state.ObjectItems.Add(new PdfTextObject());
            item.Translate(distance + 1, 0);
            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentClipWriter.WriteGap(state, ref builder, item, 0, 1);
                return shared || singular
                    ? builder.WrittenSpan.SequenceEqual("a b"u8)
                    : builder.WrittenSpan.IndexOf(odd ? "W*\nn\n"u8 : "W\nn\n"u8) >= 0;
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>Axis-aligned rectangles keep their original dimensions, while any shear needs all four transformed corners.</summary>
    [Test]
    public void RectangleDimensionsSurviveTranslationsAndSmallShears() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (horizontal, shear, offset) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var state = new PdfPageContent(doc, null, null, null, Matrix3x2.Identity, "x"u8.ToArray(), 0);
            PdfPathSegment[] segments =
            [
                default,
                new(PdfPathSegmentKind.Rectangle, 0, 0, 1, LongSide, 0, 0),
                new(PdfPathSegmentKind.MoveTo, 1, 0, 0, 0, 0, 0),
                new(PdfPathSegmentKind.LineTo, 1, 1, 0, 0, 0, 0),
                new(PdfPathSegmentKind.CurveTo, 1, 0, 0, 1, 1, 1),
                new(PdfPathSegmentKind.Close, 0, 0, 0, 0, 0, 0),
            ];
            var clip = new ClipNode(null, new(segments, Matrix3x2.Identity, false, default), default, new(0, 1));
            var item = new PdfPathObject { Source = new(1, 1), ClipChain = clip };
            item.Transform(new(1, shear && !horizontal ? Shear : 0, shear && horizontal ? Shear : 0, 1, LongSide, offset));
            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentClipWriter.WriteGap(state, ref builder, item, 0, 0);
                var result = Encoding.ASCII.GetString(builder.WrittenSpan);
                return (shear ? !result.Contains(" re\n", StringComparison.Ordinal) : result.Contains(" 1 100000000 re\n", StringComparison.Ordinal))
                    && result.Contains(" c\nh\nW\nn\n", StringComparison.Ordinal);
            }
            finally
            {
                builder.Dispose();
            }
        });
}
