// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that choice indices describe the same multiset as the field values.</summary>
public sealed class FormChoicesFuzzTests
{
    /// <summary>A selection large enough to use counted export values.</summary>
    private const int Large = 80;

    /// <summary>A fractional index that must not select the zeroth option.</summary>
    private const double Fraction = 0.5;

    /// <summary>Long labels require rented comparison storage.</summary>
    private const int LongText = 320;

    /// <summary>The longest export name compared without renting storage.</summary>
    private const int StackNames = 128;

    /// <summary>The number of generated option tables.</summary>
    private const int Samples = 20;

    /// <summary>Scalar indices select only whole in-range options, and incomplete option pairs have no label.</summary>
    [Test]
    public void ScalarIndicesAndMissingLabelsDoNotSelectPhantomOptions() =>
        Gen.Byte.Sample(static suffix =>
        {
            var value = PdfValue.FromString([suffix]);
            var field = new PdfDictionary(null);
            if (FormChoices.GetLabels(field).Length != 0 || !FormChoices.GetLabelBytes(field, 0).IsEmpty)
            {
                return false;
            }

            var options = new PdfArray(null, [PdfValue.FromArray(new(null, [value])), value]);
            field.Set(KnownName.Opt, PdfValue.FromArray(options));
            field.Set(KnownName.I, PdfValue.FromInteger(1));
            if (FormChoices.FirstSelected(field) != 1 || FormChoices.IsSelected(field, -1, true) || FormChoices.GetLabels(field)[0].Length != 0)
            {
                return false;
            }

            field.Set(KnownName.V, value);
            if (!FormChoices.UsesSelectedIndices(field))
            {
                return false;
            }

            field.Set(KnownName.I, value);
            if (FormChoices.UsesSelectedIndices(field))
            {
                return false;
            }

            field.Set(KnownName.I, PdfValue.FromInteger(long.MaxValue));
            _ = field.Remove(KnownName.V);
            return FormChoices.FirstSelected(field) == -1;
        });

    /// <summary>Consistent duplicate values match across encodings; any non-index or unmatched value invalidates the list.</summary>
    [Test]
    public void IndicesMatchExactlyTheWrittenExportValues() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Int[0, StackNames - 1])).Sample(
            static (large, longName, offset) =>
            {
                var count = large ? Large : 1;
                var name = new string('a', (longName ? StackNames : 0) + offset + 1);
                var ascii = PdfValue.FromString(Encoding.ASCII.GetBytes(name));
                var utf = PdfValue.FromString([.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes(name)]);
                var options = new PdfArray(null);
                options.Add(PdfValue.FromArray(new(null, [ascii, utf])));
                var indices = new PdfArray(null);
                var values = new PdfArray(null);
                for (var i = 0; i < count; i++)
                {
                    indices.Add(PdfValue.FromInteger(i));
                    values.Add(utf);
                    if (i > 0)
                    {
                        options.Add(ascii);
                    }
                }

                var field = new PdfDictionary(null);
                field.Set(KnownName.Opt, PdfValue.FromArray(options));
                field.Set(KnownName.V, PdfValue.FromArray(values));
                field.Set(KnownName.I, PdfValue.FromArray(indices));
                if (!FormChoices.UsesSelectedIndices(field) || FormChoices.FirstSelected(field) != 0)
                {
                    return false;
                }

                indices.SetAt(0, PdfValue.FromReal(Fraction));
                if (FormChoices.UsesSelectedIndices(field) || FormChoices.IsSelected(field, 0, true))
                {
                    return false;
                }

                indices.SetAt(0, PdfValue.FromInteger(count));
                if (FormChoices.UsesSelectedIndices(field))
                {
                    return false;
                }

                indices.SetAt(0, PdfValue.FromInteger(0));
                values.SetAt(0, PdfValue.FromInteger(0));
                if (FormChoices.UsesSelectedIndices(field))
                {
                    return false;
                }

                values.SetAt(0, PdfValue.FromString("b"u8.ToArray()));
                if (FormChoices.UsesSelectedIndices(field))
                {
                    return false;
                }

                values.RemoveAt(0);
                if (FormChoices.UsesSelectedIndices(field))
                {
                    return false;
                }

                field.Set(KnownName.V, utf);
                return FormChoices.UsesSelectedIndices(field) == !large;
            },
            iter: Samples);

    /// <summary>Without reliable indices the first real matching export wins, even for long encoded text.</summary>
    [Test]
    public void ScalarAndArrayValuesCompareByDecodedText() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (suffix, longText) =>
        {
            var name = new string('x', longText ? LongText + suffix : suffix + 1);
            var value = PdfValue.FromString(Encoding.ASCII.GetBytes(name));
            var other = PdfValue.FromString("other"u8.ToArray());
            var field = new PdfDictionary(null);
            var options = new PdfArray(null, [other, value]);
            field.Set(KnownName.Opt, PdfValue.FromArray(options));
            field.Set(KnownName.V, value);
            if (FormChoices.FirstSelected(field) != 1 || !FormChoices.IsSelected(field, 1, false))
            {
                return false;
            }

            field.Set(KnownName.V, PdfValue.FromArray(new(null, [PdfValue.FromInteger(0), value])));
            if (FormChoices.FirstSelected(field) != 1 || !FormChoices.IsSelected(field, 1, false) || FormChoices.IsSelected(field, 0, false))
            {
                return false;
            }

            options.SetAt(1, other);
            if (FormChoices.FirstSelected(field) != -1)
            {
                return false;
            }

            field.Set(KnownName.V, value);
            return FormChoices.FirstSelected(field) == -1;
        });
}
