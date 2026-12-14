// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks what text and dividers are actually drawn for the different text-field layouts.</summary>
public sealed class FormTextAppearanceFuzzTests
{
    /// <summary>The number of cells in the comb fixture.</summary>
    private const int Cells = 4;

    /// <summary>The maximum quadding value, which selects right alignment.</summary>
    private const int Right = 2;

    /// <summary>A small page fits a line but not necessarily a whole paragraph.</summary>
    private const int Side = 24;

    /// <summary>Single-line text shrinks to fit a narrow field. Comb text keeps the height-based size for its cells.</summary>
    [Test]
    public void WidthLimitsOnlyNonCombText() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (comb, characteristics, extra) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var widget = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.MaxLen, PdfValue.FromInteger(Cells));
            widget.Set(KnownName.DA, PdfValue.FromString("/Helv 0 Tf"u8.ToArray()));
            var style = new PdfDictionary(doc.Objects);
            style.Set(KnownName.S, PdfValue.FromName(KnownName.I));
            widget.Set(KnownName.BS, PdfValue.FromDictionary(style));
            if (characteristics)
            {
                widget.Set(KnownName.MK, PdfValue.FromDictionary(new(doc.Objects)));
            }

            var context = new AppearanceContext(doc.Objects, widget, widget, PdfFieldType.Text, comb ? PdfFieldFlags.Comb : default, null, null) { CancellationToken = budget.Token };
            const string value = "WWWW";
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, Cells + 1, Side])));
            var narrow = DefaultAppearance.Parse(FormTextAppearance.CreateText(context, value).DecodeToArray(budget.Token)).FontSize;
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, (Side * Cells) + extra, Side])));
            var wide = DefaultAppearance.Parse(FormTextAppearance.CreateText(context, value).DecodeToArray(budget.Token)).FontSize;
            return narrow > 0 && (comb ? Math.Abs(narrow - wide) < float.Epsilon : narrow < wide);
        });

    /// <summary>Comb fields show one operator per cell, truncate excess characters, and never show unmasked password text.</summary>
    [Test]
    public void CombFieldsLimitTheirPaintedCharacters() =>
        Gen.Select(Gen.Int[0, Right], Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (alignment, password, shortText, seed) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var field = new PdfDictionary(doc.Objects);
            var widget = new PdfDictionary(doc.Objects);
            var mk = new PdfDictionary(doc.Objects);
            var border = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, Side + seed, Side])));
            widget.Set(KnownName.BS, PdfValue.FromDictionary(border));
            border.Set(KnownName.W, PdfValue.FromInteger(1));
            field.Set(KnownName.Q, PdfValue.FromInteger(alignment));
            field.Set(KnownName.MaxLen, PdfValue.FromInteger(Cells));
            var flags = password ? PdfFieldFlags.Comb | PdfFieldFlags.Password : PdfFieldFlags.Comb;
            var context = new AppearanceContext(doc.Objects, widget, field, PdfFieldType.Text, flags, null, null) { CancellationToken = budget.Token };
            var text = shortText ? "BC" : "ABCDE";
            if (!shortText)
            {
                widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
            }

            foreach (var color in new PdfArray?[] { null, PdfArray.FromNumbers(null, [0, 0]), PdfArray.FromNumbers(null, [0]) })
            {
                if (color is not null)
                {
                    widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
                    mk.Set(KnownName.BC, PdfValue.FromArray(color));
                }

                var content = Encoding.ASCII.GetString(FormTextAppearance.CreateText(context, text).DecodeToArray(budget.Token));
                var shown = content.Split('\n').Where(static line => line.EndsWith(" Tj", StringComparison.Ordinal)).Select(static line => line[1]);
                var count = Math.Min(text.Length, Cells);
                if (!shown.SequenceEqual(password ? new string('*', count) : text[..count]) || content.Contains(" l\n", StringComparison.Ordinal) != (color?.Count == 1))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Stream and array values are decoded before layout. Wrapping may change line breaks but does not lose letters.</summary>
    [Test]
    public void TextValueRepresentationsAgree() =>
        Gen.Select(Gen.Int[0, Right], Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (alignment, fit, narrow, seed) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var widget = new PdfDictionary(doc.Objects);
            var form = new PdfDictionary(doc.Objects);
            form.Set(KnownName.Q, PdfValue.FromInteger(alignment));
            widget.Set(KnownName.DA, PdfValue.FromString(fit ? "/Helv 0 Tf"u8.ToArray() : "/Helv 12 Tf"u8.ToArray()));
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, narrow ? 1 : Side + seed, Side])));
            var context = new AppearanceContext(doc.Objects, widget, widget, PdfFieldType.Text, PdfFieldFlags.Multiline, form, null) { CancellationToken = budget.Token };
            const string display = "AB CD\nEF";
            var bytes = "AB CD\nEF"u8.ToArray();
            var array = new PdfArray(doc.Objects);
            var blank = FormTextAppearance.CreateText(context, PdfValue.FromArray(array)).DecodeToArray(budget.Token);
            if (Encoding.ASCII.GetString(blank).Contains(" Tj", StringComparison.Ordinal))
            {
                return false;
            }

            array.Add(PdfValue.FromString(bytes));
            var expected = FormTextAppearance.CreateText(context, display).DecodeToArray(budget.Token);
            var printed = Encoding.ASCII.GetString(expected).Split('\n').Where(static line => line.EndsWith(") Tj", StringComparison.Ordinal)).Select(static line => line[1..^") Tj".Length]);
            return string.Concat(printed).Replace(" ", string.Empty, StringComparison.Ordinal) == "ABCDEF"
                && FormTextAppearance.CreateText(context, PdfValue.FromArray(array)).DecodeToArray(budget.Token).AsSpan().SequenceEqual(expected)
                && FormTextAppearance.CreateText(context, PdfValue.FromStream(new(new(doc.Objects), bytes))).DecodeToArray(budget.Token).AsSpan().SequenceEqual(expected);
        });
}
