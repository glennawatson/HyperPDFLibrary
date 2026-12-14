// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks regenerated images, clipping, marked content and transparency resources.</summary>
public sealed class PdfPageContentWriterFuzzTests
{
    /// <summary>One quarter of a frame.</summary>
    private const float Quarter = 0.25F;

    /// <summary>The number of page edits per property.</summary>
    private const int Samples = 24;

    /// <summary>Preserve mode retains the original image operator spelling when an edit changes only its crop.</summary>
    [Test]
    public void UnchangedImageDataRetainsItsSourceOperator() =>
        Gen.Byte.Sample(static offset =>
        {
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Mixed(), null);
            var page = PdfPageContentReader.Read(doc, 0);
            var image = page.Objects.OfType<PdfImageObject>().First(static item => !item.IsInline);
            image.SetCrop(Quarter, 0, 0, offset / (float)byte.MaxValue * Quarter);
            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentWriter.WriteImage(page, ref builder, image, PdfRegenerateMode.Preserve);
                return builder.WrittenSpan[..^1].SequenceEqual(page.Source.Slice(image.Source.Start, image.Source.Length)) && builder.WrittenSpan[^1] == '\n';
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>Only editable objects are rewritten unless changed. A crop needs invertible finite geometry except on an image or a form, which own a unit frame.</summary>
    [Test]
    public void CropsRequireUsableGeometry() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (singular, unbounded, deleted) =>
        {
            var path = new PdfPathObject { Matrix = singular ? default : Matrix3x2.Identity, OriginalBounds = unbounded ? PdfPageObject.Unbounded : new(0, 0, 1, 1) };
            PdfPageObject[] objects = [path, new PdfTextObject { IsOpaque = true }, new PdfImageObject { IsInline = true }, new PdfShadingObject(), new PdfTextObject(), new PdfImageObject()];
            foreach (var obj in objects)
            {
                if (deleted)
                {
                    obj.Delete();
                }

                var opaque = obj is PdfTextObject { IsOpaque: true } or PdfImageObject { IsInline: true };
                if (PdfPageContentWriter.ShouldWrite(obj, PdfRegenerateMode.Preserve) != deleted || PdfPageContentWriter.ShouldWrite(obj, PdfRegenerateMode.Rewrite) != (deleted || !opaque))
                {
                    return false;
                }
            }

            path.SetCrop(0, 0, Quarter, 0);
            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentWriter.WriteCrop(ref builder, path);
                return builder.WrittenSpan.EndsWith("W\nn\n"u8) == (!singular && !unbounded);
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>A stored replacement and newly encoded pixels both keep their frame and are readable after applying the page.</summary>
    [Test]
    public void StoredAndDecodedReplacementsKeepTheirFrame() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (pixel, stored) =>
            {
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Mixed(), null);
                var content = PdfPageContentReader.Read(doc, 0);
                var first = content.Objects.OfType<PdfImageObject>().First();
                var target = content.Objects.OfType<PdfImageObject>().Last();
                if (stored)
                {
                    target.ReplaceWithImage(content.Resources!.GetDictionary(KnownName.XObject)!.GetRaw(first.Name).AsReference());
                }
                else
                {
                    target.SetPixels(1, 1, PdfImagePixelFormat.Gray8, [pixel]);
                }

                target.SetCrop(Quarter, 0, 0, 0);
                var form = content.Objects.OfType<PdfFormObject>().Single();
                form.SetCrop(0, Quarter, 0, 0);
                _ = form.GetContent();
                PdfPageContentApplication.Apply(content, PdfRegenerateMode.Rewrite);
                var result = PdfPageContentReader.Read(doc, 0);
                var image = result.Objects.OfType<PdfImageObject>().Last();
                return result.Objects.OfType<PdfFormObject>().Single().IsClipped && image.IsClipped && !image.IsInline && image.Bounds == target.Bounds
                    && image.GetDecodedData().AsSpan().SequenceEqual(stored ? first.GetDecodedData() : [pixel]);
            },
            iter: Samples);

    /// <summary>Changing a text object's blend mode restores the previous mode even when the original came from an array.</summary>
    [Test]
    public void TextBlendModesAreRestored() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (prior, opacity) =>
            {
                var original = prior ? "/BM [/Screen /Normal]" : "/BM []";
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page("/S gs BT /F1 1 Tf (A) Tj ET", $"/ExtGState << /S << {original} >> >>"), null);
                var content = PdfPageContentReader.Read(doc, 0);
                var text = content.Objects.OfType<PdfTextObject>().Single();
                text.SetOpacity(opacity / (float)byte.MaxValue);
                foreach (var mode in Enum.GetValues<PdfBlendMode>())
                {
                    text.SetBlendMode(mode);
                    _ = PdfPageContentWriter.Regenerate(content);
                    var changed = content.Generated[0].Value.AsDictionary()!;
                    var restored = content.Generated[^1].Value.AsDictionary()!;
                    if (doc.Objects.Names.GetString(changed.GetName(KnownName.BM)) != mode.ToString()
                        || doc.Objects.Names.GetString(restored.GetName(KnownName.BM)) != (prior ? "Screen" : "Normal"))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A scrubbed mark retains its tag and MCID but not its replacement text; an artifact retains no properties.</summary>
    [Test]
    public void ScrubbingDoesNotChangeTheOriginalPropertyDictionary() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (inline, properties, artifact) =>
        {
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(string.Empty), null);
            var content = PdfPageContentReader.Read(doc, 0);
            var name = doc.Objects.Names.Intern("metadata"u8);
            var list = new PdfDictionary(doc.Objects);
            list.Set(KnownName.MCID, PdfValue.FromInteger(1));
            list.Set(KnownName.ActualText, PdfValue.FromString("private"u8.ToArray()));
            list.Set(KnownName.Alt, PdfValue.FromString("alternate"u8.ToArray()));
            var mark = new PdfMark(KnownName.P, properties ? list : null, inline ? default : name);
            mark.Scrub();
            mark.SetArtifact(artifact);
            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentWriter.WriteMarkBegin(content, ref builder, mark);
                var written = Encoding.ASCII.GetString(builder.WrittenSpan);
                var generated = content.Generated.LastOrDefault()?.Value.AsDictionary();
                return mark.IsScrubbed && list.ContainsKey(KnownName.ActualText) && list.ContainsKey(KnownName.Alt)
                    && !written.Contains("private", StringComparison.Ordinal) && !written.Contains("alternate", StringComparison.Ordinal)
                    && written.Contains(artifact ? "/Artifact BMC" : "/P", StringComparison.Ordinal)
                    && (generated?.GetInt32(KnownName.MCID) == 1) == (properties && !inline && !artifact);
            }
            finally
            {
                builder.Dispose();
            }
        });
}
