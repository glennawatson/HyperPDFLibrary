// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inherited boxes and transforms between user, viewer and physical coordinates at every rotation.</summary>
public sealed class PdfPageFuzzTests
{
    /// <summary>A quarter turn in degrees.</summary>
    private const int Quarter = 90;

    /// <summary>The page-box coordinate and extent limit.</summary>
    private const float Limit = 1_000_000;

    /// <summary>A representable user unit whose square underflows.</summary>
    private const float Tiny = 1e-30F;

    /// <summary>Single precision round-trip tolerance in user coordinates.</summary>
    private const float Tolerance = 0.001F;

    /// <summary>Physical and logical transforms are mutual inverses even when the square of the user unit is not representable.</summary>
    [Test]
    public void PageTransformsKeepThePointAndTheBoundary() =>
        Gen.Select(Gen.SByte, Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (turns, offset, tiny, disjoint) =>
        {
            var tree = new PdfDictionary(null);
            var media = new PdfRectangle(0, 0, offset + 1, offset + 1);
            var crop = disjoint ? new PdfRectangle(-1, -1, 0, 0) : new PdfRectangle(0, 0, 1, 1);
            tree.Set(KnownName.MediaBox, PdfValue.FromArray(media.ToArray(null)));
            tree.Set(KnownName.CropBox, PdfValue.FromArray(crop.ToArray(null)));
            tree.Set(KnownName.Rotate, PdfValue.FromInteger(turns * Quarter));
            tree.Set(KnownName.Resources, PdfValue.FromDictionary(new(null)));
            var inherited = default(InheritedAttributes).With(tree).With(new(null));
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.UserUnit, PdfValue.FromReal(tiny ? Tiny : offset + 1));
            dictionary.Set(KnownName.ArtBox, PdfValue.FromArray(crop.ToArray(null)));
            var page = new PdfPage(1, default, dictionary, inherited);
            var expected = disjoint ? media : crop;
            var p = new Vector2(offset, 1);
            foreach (var boundary in Enum.GetValues<PdfPageBox>())
            {
                if (page.GetBox(boundary) != (boundary == PdfPageBox.Media ? media : expected))
                {
                    return false;
                }
            }

            var viewer = page.ToViewerRectangle(expected);
            var physical = page.ToPhysicalRectangle(expected);
            return Vector2.Distance(p, page.ToUser(page.ToViewer(p))) < Tolerance && Vector2.Distance(p, page.FromPhysical(page.ToPhysical(p))) < Tolerance
                && Math.Abs(viewer.Width - page.Width) < Tolerance && Math.Abs(viewer.Height - page.Height) < Tolerance
                && Math.Abs(physical.Width - page.PhysicalWidth) < Tolerance && Math.Abs(physical.Height - page.PhysicalHeight) < Tolerance;
        });

    /// <summary>Each coordinate and each extent is bounded independently. Out-of-range units and unknown boundaries have explicit fallbacks or errors.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task RejectsUnusableDimensions() =>
        Gen.Byte.SampleAsync(async extra =>
        {
            var edge = Limit + extra;
            PdfRectangle[] boxes =
            [
                default, new(0, 0, edge, 1), new(0, 0, 1, edge),
                new(-edge, 0, -edge + 1, 1), new(0, -edge, 1, -edge + 1),
                new(edge - 1, 0, edge, 1), new(0, edge - 1, 1, edge),
            ];
            foreach (var box in boxes)
            {
                await Assert.That(PdfPage.IsUsableBox(box)).IsFalse();
            }

            var dictionary = new PdfDictionary(null);
            double[] units = [0, -1, double.MaxValue, float.Epsilon, double.NaN, Limit + 1];
            foreach (var unit in units)
            {
                dictionary.Set(KnownName.UserUnit, PdfValue.FromReal(unit));
                await Assert.That(PdfPage.ReadUserUnit(dictionary)).IsEqualTo(1F);
            }

            var page = new PdfPage(0, default, dictionary, default);
            await Assert.That(page.MediaBox).IsEqualTo(PdfPage.DefaultMediaBox);
            await Assert.That(() => page.GetBox((PdfPageBox)(-1))).Throws<ArgumentOutOfRangeException>();
        });
}
