// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that transforming annotation geometry preserves indirect identities and appearance state keys.</summary>
public sealed class PdfAnnotationTransformFuzzTests
{
    /// <summary>The most generated transformations to apply.</summary>
    private const int Samples = 32;

    /// <summary>Translating a point list moves complete pairs but not a trailing unpaired coordinate.</summary>
    [Test]
    public void PointListsAndInkFollowTheRectangle() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(
            static (x, y, indirect) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                using var tx = PdfDocumentEditing.BeginEdit(doc, "Translate");
                var annotation = new PdfDictionary(store);
                var bounds = new PdfRectangle(0, 1, 1, 1 + 1);
                annotation.Set(KnownName.Rect, PdfValue.FromArray(bounds.ToArray(store)));
                var points = PdfValue.FromArray(PdfArray.FromNumbers(store, [0, 1, x]));
                KnownName[] keys = [KnownName.QuadPoints, KnownName.Vertices, KnownName.L, KnownName.CL];
                foreach (var key in keys)
                {
                    annotation.Set(key, points);
                }

                var ink = new PdfArray(store);
                ink.Add(points);
                ink.Add(PdfValue.Null);
                annotation.Set(KnownName.InkList, PdfValue.FromArray(ink));
                var annots = new PdfArray(store);
                var value = PdfValue.FromDictionary(annotation);
                annots.Add(indirect ? PdfValue.FromReference(tx.Add(value)) : value);
                annots.Add(PdfValue.FromInteger(x));
                annots.Add(annots.GetRaw(0));
                var moved = PdfAnnotationTransform.Transform(tx, store, annots, Matrix3x2.CreateTranslation(x, y));
                var copy = moved.GetDictionary(0)!;
                if (!copy.TryGetRectangle(KnownName.Rect, out var rect) || rect != new PdfRectangle(x, y + 1, x + 1, y + 1 + 1)
                    || !moved.GetDictionary(moved.Count - 1)!.TryGetRectangle(KnownName.Rect, out var repeated) || repeated != rect
                    || moved.GetRaw(0).IsReference != indirect || moved.GetRaw(1).AsInt32() != x || ReferenceEquals(copy, annotation))
                {
                    return false;
                }

                var stroke = copy.GetArray(KnownName.InkList)!;
                return stroke.GetRaw(1).IsNull && CoordinatesMatch(stroke.GetArray(0)!, x, y) && Array.TrueForAll(keys, key => CoordinatesMatch(copy.GetArray(key)!, x, y));
            },
            iter: Samples);

    /// <summary>Each usable reference in the appearance dictionary gets its own transformed form. Other entries stay untouched.</summary>
    [Test]
    public void WrappedFormsKeepTheirSourceAndIgnoreTranslation() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (completeMatrix, hasBox, shift) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                using var tx = PdfDocumentEditing.BeginEdit(doc, "Wrap appearance");
                var header = new PdfDictionary(store);
                if (hasBox)
                {
                    header.Set(KnownName.BBox, PdfValue.FromArray(PdfArray.FromNumbers(store, [0, 0, 1, 1])));
                }

                header.Set(KnownName.Matrix, PdfValue.FromArray(completeMatrix ? PdfArray.FromNumbers(store, [1, 0, 0, 1, 1, 0]) : PdfArray.FromNumbers(store, [1])));
                var direct = PdfValue.FromStream(new(header, []));
                var original = PdfValue.FromReference(tx.Add(direct));
                var states = new PdfDictionary(store);
                states.Set(KnownName.Yes, original);
                states.Set(KnownName.Off, direct);
                states.Set(KnownName.P, PdfValue.FromInteger(shift));
                var ap = new PdfDictionary(store);
                ap.Set(KnownName.N, PdfValue.FromDictionary(states));
                ap.Set(KnownName.R, original);
                ap.Set(KnownName.D, PdfValue.FromInteger(shift));
                var annot = new PdfDictionary(store);
                annot.Set(KnownName.AP, PdfValue.FromDictionary(ap));
                var annots = new PdfArray(store);
                annots.Add(PdfValue.FromDictionary(annot));
                var matrix = new Matrix3x2(0, 1, -1, 0, shift, shift);
                var changed = PdfAnnotationTransform.Transform(tx, store, annots, matrix).GetDictionary(0)!.GetDictionary(KnownName.AP)!;
                var written = changed.GetDictionary(KnownName.N)!;
                if (written.GetRaw(KnownName.Off) != direct || written.GetRaw(KnownName.P) != states.GetRaw(KnownName.P) || changed.GetRaw(KnownName.D) != ap.GetRaw(KnownName.D))
                {
                    return false;
                }

                if (!hasBox)
                {
                    return changed.GetRaw(KnownName.R) == original && written.GetRaw(KnownName.Yes) == original;
                }

                var expected = new PdfRectangle(-1, completeMatrix ? 1 : 0, 0, completeMatrix ? 1 + 1 : 1);
                var wrapper = written.Get(KnownName.Yes).AsStream()!.Dictionary;
                return wrapper.TryGetRectangle(KnownName.BBox, out var box) && box == expected && changed.GetRaw(KnownName.R) != original
                    && wrapper.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.XObject)!.GetRaw(store.Names.Intern("Ap"u8)) == original;
            },
            iter: Samples);

    /// <summary>Checks the pair in a transformed point list and its untouched trailing coordinate.</summary>
    /// <param name="array">The transformed list.</param>
    /// <param name="x">The horizontal translation and last coordinate.</param>
    /// <param name="y">The vertical translation.</param>
    /// <returns>Whether the translation was applied exactly once.</returns>
    private static bool CoordinatesMatch(PdfArray array, int x, int y)
    {
        const int trailing = 2;
        return Math.Abs(array.GetNumber(0) - x) <= 0 && Math.Abs(array.GetNumber(1) - (y + 1)) <= 0 && Math.Abs(array.GetNumber(trailing) - x) <= 0;
    }
}
