// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that check boxes and radio buttons add their mark without replacing the border or background.</summary>
public sealed class FormButtonAppearanceFuzzTests
{
    /// <summary>The default page size in the widget fixture.</summary>
    private const int Side = 100;

    /// <summary>Every supported mark is painted over, not in place of, its off-state appearance.</summary>
    [Test]
    public void OnlyTheMarkChangesBetweenStates() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (radio, tiny, extra) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var widget = new PdfDictionary(doc.Objects);
            var side = tiny ? 1 : Side + extra;
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, side, side])));
            var style = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.BS, PdfValue.FromDictionary(style));
            var mk = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
            var context = new AppearanceContext(doc.Objects, widget, widget, radio ? PdfFieldType.RadioButton : PdfFieldType.CheckBox, default, null, null);
            foreach (var caption in new[] { string.Empty, "4", "8", "l", "u", "n", "H", "?" })
            {
                mk.Set(KnownName.CA, PdfValue.FromString(Encoding.ASCII.GetBytes(caption)));
                foreach (var border in new[] { KnownName.S, KnownName.D, KnownName.U, KnownName.I, KnownName.B })
                {
                    style.Set(KnownName.S, PdfValue.FromName(border));
                    mk.Set(KnownName.BC, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [1, 0, 1])));
                    var off = FormButtonAppearance.CreateButton(context, false).DecodeToArray(budget.Token);
                    var on = FormButtonAppearance.CreateButton(context, true).DecodeToArray(budget.Token);
                    if (!on.AsSpan().StartsWith(off) || (on.Length > off.Length) == tiny)
                    {
                        return false;
                    }

                    if (!tiny && !HasMark(on.AsSpan(off.Length), caption, radio))
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>Checks the operator that paints the mark, independently of its position and scale.</summary>
    /// <param name="operators">Just the bytes added in the on state.</param>
    /// <param name="caption">The mark code.</param>
    /// <param name="radio">Whether an omitted caption selects a circle.</param>
    /// <returns>Whether those bytes paint the expected shape.</returns>
    private static bool HasMark(ReadOnlySpan<byte> operators, string caption, bool radio)
    {
        if (caption == "8")
        {
            return operators.IndexOf("S\n"u8) >= 0;
        }

        var circle = caption == "l" || (caption.Length == 0 && radio);
        return (operators.IndexOf(" c\n"u8) >= 0) == circle && operators.IndexOf("f\n"u8) >= 0;
    }
}
