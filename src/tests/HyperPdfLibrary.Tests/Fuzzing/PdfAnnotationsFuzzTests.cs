// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks annotation dictionary edits independently of how a viewer draws them.</summary>
public sealed class PdfAnnotationsFuzzTests
{
    /// <summary>The number of generated dictionaries.</summary>
    private const int Samples = 64;

    /// <summary>A numeric string longer than a number formatting buffer.</summary>
    private const int Padding = 80;

    /// <summary>Gray and black ink encode complementary levels. Missing, transparent and malformed colours remain distinct.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task MissingEntriesAndAlternativeColorSpaces() =>
        Gen.Byte.SampleAsync(
            static async level =>
            {
                var annotation = new PdfDictionary(null);
                await Assert.That(PdfAnnotations.GetDate(annotation, KnownName.M)).IsNull();
                await Assert.That(PdfAnnotations.GetRectangle(annotation)).IsEqualTo(default(PdfRectangle));
                await Assert.That(PdfAnnotations.GetBorderWidth(annotation)).IsEqualTo(0);
                annotation.Set(KnownName.Border, PdfValue.FromArray(new(null)));
                await Assert.That(PdfAnnotations.GetBorderWidth(annotation)).IsEqualTo(0);
                await Assert.That(PdfAnnotations.TryGetColor(annotation, KnownName.C, out _)).IsFalse();
                var expected = level * 0x010101U;
                var component = level / (float)byte.MaxValue;
                foreach (var channels in new float[][] { [component], [0, 0, 0, 1 - component] })
                {
                    annotation.Set(KnownName.C, PdfValue.FromArray(PdfArray.FromNumbers(null, channels)));
                    await Assert.That(PdfAnnotations.TryGetColor(annotation, KnownName.C, out var color)).IsTrue();
                    await Assert.That(color).IsEqualTo(expected);
                }

                annotation.Set(KnownName.C, PdfValue.FromArray(new(null)));
                await Assert.That(PdfAnnotations.TryGetColor(annotation, KnownName.C, out var transparent)).IsTrue();
                await Assert.That(transparent).IsEqualTo(0U);
                annotation.Set(KnownName.C, PdfValue.FromArray(PdfArray.FromNumbers(null, [0, 0])));
                await Assert.That(PdfAnnotations.TryGetColor(annotation, KnownName.C, out _)).IsFalse();
                await Assert.That(() => PdfAnnotations.SetQuadPoints(annotation, [Vector2.Zero])).Throws<ArgumentException>();
                var output = default(PdfStrokeBuffer);
                try
                {
                    var count = PdfAnnotations.ReadInkList(annotation, ref output) + PdfAnnotations.ReadPoints(annotation, KnownName.Vertices, ref output);
                    if (count != 0 || output.StrokeCount != 0)
                    {
                        throw new InvalidOperationException("Missing point arrays must not add a stroke.");
                    }
                }
                finally
                {
                    output.Dispose();
                }
            },
            iter: Samples);

    /// <summary>State dictionaries choose the selected normal appearance; assigning a single appearance clears that state.</summary>
    [Test]
    public void ResolvesAppearancesAndReplies() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (suffix, selected, typed) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var parent = typed ? PdfAnnotations.Create(store, KnownName.Text, default) : new PdfDictionary(store);
                var mark = PdfAnnotations.Create(store, KnownName.Text, default);
                var form = new PdfStream(new(store), [suffix]);
                var states = new PdfDictionary(store);
                states.Set(KnownName.ON, PdfValue.FromStream(form));
                var ap = new PdfDictionary(store);
                ap.Set(KnownName.N, PdfValue.FromDictionary(states));
                mark.Set(KnownName.AP, PdfValue.FromDictionary(ap));
                if (selected)
                {
                    mark.Set(KnownName.AS, PdfValue.FromName(KnownName.ON));
                }

                if ((PdfAnnotations.GetNormalAppearance(mark) == form) != selected || PdfAnnotations.GetInReplyTo(mark) is not null)
                {
                    return false;
                }

                var id = PdfAnnotations.SetNormalAppearance(store, mark, form);
                PdfAnnotations.SetInReplyTo(mark, StoreEditing.Add(store, PdfValue.FromDictionary(parent)));
                PdfAnnotations.SetReviewState(mark, "Accepted"u8);
                return id.IsValid && !mark.ContainsKey(KnownName.AS) && PdfAnnotations.GetNormalAppearance(mark) == form
                    && (PdfAnnotations.GetInReplyTo(mark) == parent) == typed && PdfAnnotations.TextEquals(mark, KnownName.State, "Accepted"u8)
                    && PdfAnnotations.RemoveAppearance(mark) && !PdfAnnotations.RemoveAppearance(mark) && PdfAnnotations.GetNormalAppearance(mark) is null;
            },
            iter: Samples);

    /// <summary>A text token compares by its full content, not its prefix, in all PDF string encodings.</summary>
    [Test]
    public void TextComparisonDistinguishesNameStringAndOtherKinds() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Encoding.ASCII, Encoding.UTF8, Encoding.BigEndianUnicode)),
            Gen.Byte,
            Gen.Const(shape.Flag()))).Sample(
            static (encoding, value, owned) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var annotation = new PdfDictionary(owned ? document.Objects : null);
                const KnownName key = KnownName.State;
                var text = string.Create(CultureInfo.InvariantCulture, $"State{value}");
                var ascii = Encoding.ASCII.GetBytes(text);
                annotation.Set(key, PdfValue.FromString(encoding.GetPreamble()));
                if (PdfAnnotations.HasText(annotation, key))
                {
                    return false;
                }

                annotation.Set(key, PdfValue.FromString([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]));
                if (!PdfAnnotations.HasText(annotation, key) || !PdfAnnotations.TextEquals(annotation, key, ascii)
                    || PdfAnnotations.TextEquals(annotation, key, ascii.AsSpan(1)) || PdfAnnotations.TextEquals(annotation, key, Encoding.ASCII.GetBytes(text.ToLowerInvariant())))
                {
                    return false;
                }

                annotation.Set(key, PdfValue.FromName(document.Objects.Names.Intern(ascii)));
                var matches = PdfAnnotations.HasText(annotation, key) && PdfAnnotations.TextEquals(annotation, key, ascii) == owned;
                annotation.Set(key, PdfValue.FromBoolean(true));
                return matches && !PdfAnnotations.HasText(annotation, key) && !PdfAnnotations.TextEquals(annotation, key, ascii);
            },
            iter: Samples);

    /// <summary>Values stored as text round-trip even at the finite float limits. String parsing consumes the entire number in the correct encoding.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task NumberTextReadsWholeEncodedValues() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Pick(Encoding.ASCII, Encoding.UTF8, Encoding.BigEndianUnicode)))).SampleAsync(
            static async (value, encoding) =>
            {
                var annotation = new PdfDictionary(null);
                const KnownName key = KnownName.Contents;
                foreach (var number in new float[] { value, float.MaxValue, float.MinValue })
                {
                    PdfAnnotations.SetNumberText(annotation, key, number);
                    await Assert.That(PdfAnnotations.GetNumberText(annotation, key)).IsEqualTo(number);
                }

                foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    await Assert.That(() => PdfAnnotations.SetNumberText(annotation, key, invalid)).Throws<ArgumentOutOfRangeException>();
                }

                var text = string.Create(CultureInfo.InvariantCulture, $"{new string(' ', Padding)}{value}");
                annotation.Set(key, PdfValue.FromString([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]));
                await Assert.That(PdfAnnotations.GetNumberText(annotation, key)).IsEqualTo(value);
                foreach (var invalid in new[] { $"{text}x", "1e1000", "NaN", "ı" })
                {
                    annotation.Set(key, PdfValue.FromString([.. encoding.GetPreamble(), .. encoding.GetBytes(invalid)]));
                    await Assert.That(PdfAnnotations.GetNumberText(annotation, key)).IsEqualTo(0);
                }

                annotation.Set(key, PdfValue.FromInteger(value));
                await Assert.That(PdfAnnotations.GetNumberText(annotation, key)).IsEqualTo(value);
            },
            iter: Samples);

    /// <summary>Geometry, colour, flags, dates and text have independent dictionary entries.</summary>
    [Test]
    public void CommonEntriesRoundTrip() =>
        Gen.Select(Gen.UInt, Gen.Byte, Gen.Bool).Sample(
            static (bits, value, owned) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var annotation = PdfAnnotations.Create(owned ? document.Objects : null, KnownName.Text, default);
                PdfRectangle box = new(0, 0, value, value);
                var date = DateTimeOffset.UnixEpoch.AddSeconds(value);
                var text = string.Create(CultureInfo.InvariantCulture, $"Label Ω {value}");
                PdfAnnotations.SetRectangle(annotation, box);
                PdfAnnotations.SetFlags(annotation, (PdfAnnotationFlags)value);
                PdfAnnotations.SetColor(annotation, KnownName.C, bits);
                PdfAnnotations.SetOpacity(annotation, value);
                PdfAnnotations.SetBorderWidth(annotation, value);
                PdfAnnotations.SetDate(annotation, KnownName.M, date);
                PdfAnnotations.SetText(annotation, KnownName.Contents, text);
                return PdfAnnotations.GetRectangle(annotation) == box && PdfAnnotations.GetFlags(annotation) == (PdfAnnotationFlags)value
                    && PdfAnnotations.TryGetColor(annotation, KnownName.C, out var color) && color == (bits & 0xFFFFFFU)
                    && Math.Abs(PdfAnnotations.GetBorderWidth(annotation) - value) < float.Epsilon && PdfAnnotations.GetDate(annotation, KnownName.M) == date
                    && PdfAnnotations.GetText(annotation, KnownName.Contents) == text && PdfAnnotations.HasText(annotation, KnownName.Contents);
            },
            iter: Samples);

    /// <summary>Reading an ink list stops at an invalid stroke length and does not discard the preceding complete strokes.</summary>
    [Test]
    public void InkListsKeepTheirStrokeBoundaries() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte.Array[1, Samples], Gen.Const(shape.Pick(0, -1, int.MaxValue)))).Sample(static (values, invalid) =>
        {
            var points = Array.ConvertAll(values, static level => new Vector2(level, -level));
            var annotation = new PdfDictionary(null);
            var output = default(PdfStrokeBuffer);
            try
            {
                PdfAnnotations.SetInkList(annotation, points, [1, invalid]);
                if (PdfAnnotations.ReadInkList(annotation, ref output) != 1 || !output.Points.SequenceEqual(points.AsSpan(0, 1)) || output.Lengths is not [1])
                {
                    return false;
                }

                output.Clear();
                PdfAnnotations.SetPoints(annotation, KnownName.Vertices, points);
                PdfAnnotations.SetQuadPoints(annotation, [points[0], points[0], points[0], points[0]]);
                return PdfAnnotations.ReadPoints(annotation, KnownName.Vertices, ref output) == points.Length
                    && output.Points.SequenceEqual(points) && output.Lengths.SequenceEqual(new[] { points.Length });
            }
            finally
            {
                output.Dispose();
            }
        });
}
