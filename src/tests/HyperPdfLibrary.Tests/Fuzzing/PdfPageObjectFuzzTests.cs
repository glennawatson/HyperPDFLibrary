// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independent path edits against the geometry and state read back from the page.</summary>
public sealed class PdfPageObjectFuzzTests
{
    /// <summary>A small crop that can be applied twice.</summary>
    private const float Margin = 0.125F;

    /// <summary>The number of generated path styles.</summary>
    private const int Samples = 64;

    /// <summary>The rounding error allowed when an opacity is written as a PDF decimal.</summary>
    private const float Tolerance = 0.00001F;

    /// <summary>Transforming and recolouring a path leaves other objects unchanged after regeneration.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task PathEditsPersistWithoutLeakingGraphicsState() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(Enum.GetValues<PdfBlendMode>())),
            Gen.Const(shape.Pick(Enum.GetValues<PdfLineCap>())))).SampleAsync(
            static async (delta, rewrite, blend, cap) =>
            {
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page("q 0 0 10 10 re B Q 12 1 1 1 re f"), null);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var content = await PdfPageContentReader.ReadAsync(doc, 0, token);
                var path = (PdfPathObject)content.Objects[0];
                var box = path.Bounds;
                var original = path.FillPaint;
                path.Translate(delta, 1);
                path.Transform(Matrix3x2.CreateTranslation(0, -1));
                await Assert.That(path.Bounds.Left).IsEqualTo(box.Left + delta);
                path.SetFillPaint(PdfPaint.FromRgb24(delta));
                path.SetStrokePaint(PdfPaint.FromCmyk(1, 0, 0, 0));
                path.SetLineStyle(new(cap, PdfLineJoin.Round, [delta + 1, 1], 0));
                path.SetOpacity((float)delta / byte.MaxValue);
                path.SetBlendMode(blend);
                path.SetCrop(Margin, 0, 0, 0);
                path.SetCrop(0, Margin, 0, 0);
                path.Delete();
                await Assert.That(path.IsDeleted && path.IsModified).IsTrue();
                path.Undelete();
                await Assert.That(path.IsRestyled && path.IsRecoloured && PdfPageContentEditing.IsModified(content)).IsTrue();
                var mode = rewrite ? PdfRegenerateMode.Rewrite : PdfRegenerateMode.Preserve;
                var bytes = await PdfPageContentWriter.RegenerateAsync(content, mode, token);
                await Assert.That(bytes.AsSpan().SequenceEqual(PdfPageContentWriter.Regenerate(content, mode))).IsTrue();
                if (rewrite)
                {
                    PdfPageContentApplication.Apply(content, mode);
                }
                else
                {
                    await PdfPageContentApplication.ApplyAsync(content, token);
                }

                var again = (await PdfPageContentReader.ReadAsync(doc, 0, token)).Objects.OfType<PdfPathObject>().Single(p => p.PaintMode == path.PaintMode);
                await Assert.That(again.IsClipped && again.ClipPaths.Count != 0).IsTrue();
                await Assert.That(again.FillPaint.ColorSpace.Is(KnownName.DeviceRGB)).IsTrue();
                await Assert.That(again.StrokePaint.ColorSpace.Is(KnownName.DeviceCMYK)).IsTrue();
                await Assert.That(again.Bounds).IsEqualTo(path.Bounds);
                await Assert.That(again.OriginalFillAlpha).IsEqualTo((float)delta / byte.MaxValue).Within(Tolerance);
                path.SetFillPaint(original);
                path.SetStrokePaint(path.OriginalStrokePaint);
                await Assert.That(path.IsRecoloured).IsFalse();
            },
            iter: Samples);

    /// <summary>Invalid appearance changes leave a previously untouched object untouched.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task RejectsInvalidAppearanceChanges() =>
        Gen.Select(Gen.Bool, Gen.Byte).SampleAsync(
            static async (start, delta) =>
            {
                var path = new PdfPathObject();
                var text = new PdfTextObject();
                var spot = new PdfPaint(KnownName.Separation, [1], default);
                var pattern = new PdfPaint(KnownName.DeviceRGB, [], KnownName.Pattern);
                var gray = PdfPaint.FromGray((float)delta / byte.MaxValue);
                var badColor = start ? PdfGradient.Linear(spot, gray, delta) : PdfGradient.Radial(gray, spot);
                var badPattern = start ? PdfGradient.Linear(pattern, gray, delta) : PdfGradient.Radial(gray, pattern);
                await Assert.That(() => path.SetGradientFill(badColor)).Throws<ArgumentException>();
                await Assert.That(() => path.SetGradientFill(badPattern)).Throws<ArgumentException>();
                await Assert.That(() => path.SetOpacity(float.NaN)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => path.SetBlendMode((PdfBlendMode)(-1))).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => path.SetLineStyle(PdfLineStyle.Solid with { Dash = [start ? float.NaN : -1] })).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => path.SetLineStyle(PdfLineStyle.Solid with { Dash = [0] })).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => text.SetCrop(0, 0, 0, 0)).Throws<InvalidOperationException>();
                await Assert.That(() => path.SetCrop(start ? float.NaN : -1, 0, 0, 0)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => path.SetCrop(1, 0, 0, 0)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => path.SetCrop(1 - Margin, 0, Margin, 0)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => path.SetCrop(0, 1 - Margin, 0, Margin)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(path.IsModified || text.IsModified).IsFalse();
                var gradient = start ? PdfGradient.Linear(gray, PdfPaint.Black, delta) : PdfGradient.Radial(PdfPaint.Black, gray);
                path.SetGradientFill(gradient);
                await Assert.That(path.FillGradient).IsSameReferenceAs(gradient);
                path.SetGradientFill(null);
                await Assert.That(path.IsRecoloured).IsFalse();
            },
            iter: Samples);
}
