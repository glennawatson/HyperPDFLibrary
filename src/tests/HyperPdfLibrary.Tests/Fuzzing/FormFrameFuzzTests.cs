// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that every supported frame rotation maps back to the page rectangle.</summary>
public sealed class FormFrameFuzzTests
{
    /// <summary>One quarter turn in degrees.</summary>
    private const int Quarter = 90;

    /// <summary>A full turn has four quarters.</summary>
    private const int Quarters = 4;

    /// <summary>Six numbers describe the rotation and translation of the appearance.</summary>
    private const int Entries = 6;

    /// <summary>The horizontal coefficient of the second basis vector.</summary>
    private const int M21 = 2;

    /// <summary>The vertical coefficient of the second basis vector.</summary>
    private const int M22 = 3;

    /// <summary>The translation entry after the linear part of the matrix.</summary>
    private const int TranslateX = 4;

    /// <summary>Turn the appearance's corners and compare the resulting extents to the unrotated widget.</summary>
    [Test]
    public void RotatedCornersCoverTheWidget() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (x, y, colored) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var widget = new PdfDictionary(doc.Objects);
            var mk = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, x + 1, y + 1])));
            mk.Set(KnownName.BC, PdfValue.FromArray(colored ? PdfArray.FromNumbers(doc.Objects, [0]) : new(doc.Objects)));
            var context = new AppearanceContext(doc.Objects, widget, widget, default, default, null, null);
            Span<float> buffer = stackalloc float[Entries];
            for (var n = -Quarters; n <= Quarters; n++)
            {
                mk.Set(KnownName.R, PdfValue.FromInteger(n * Quarter));
                var frame = FormFrame.Create(context);
                var rotation = frame.GetMatrix(buffer);
                var m = rotation.IsEmpty ? Matrix3x2.Identity : new Matrix3x2(rotation[0], rotation[1], rotation[M21], rotation[M22], rotation[TranslateX], rotation[^1]);
                var opposite = Vector2.Transform(new(frame.Width, frame.Height), m);
                var start = m.Translation;
                if (Vector2.Min(start, opposite) != Vector2.Zero || Vector2.Max(start, opposite) != new Vector2(x + 1, y + 1))
                {
                    return false;
                }
            }

            return true;
        });
}
