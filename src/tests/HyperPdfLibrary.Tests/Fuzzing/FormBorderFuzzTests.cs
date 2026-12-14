// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the precedence of border width, style and dash settings and the visibility of colourless borders.</summary>
public sealed class FormBorderFuzzTests
{
    /// <summary>The default dash length.</summary>
    private const int DefaultDash = 3;

    /// <summary>The greatest generated width.</summary>
    private const int MaximumWidth = 24;

    /// <summary>Border style overrides the old border array, and only the two raised styles remain visible without a colour.</summary>
    [Test]
    public void StyleAndWidthDetermineTheVisibleBorder() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            FuzzShapes.Signed(shape.Pick(-1, 0, 1), MaximumWidth),
            FuzzShapes.Signed(shape.Pick(-1, 0, 1), MaximumWidth),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (width, dash, hasColor, explicitWidth) =>
        {
            var widget = new PdfDictionary(null);
            var plain = FormBorder.Read(widget, hasColor);
            if (plain != new FormBorder(hasColor ? 1 : 0, FormBorderStyle.Solid, DefaultDash))
            {
                return false;
            }

            var style = new PdfDictionary(null);
            widget.Set(KnownName.BS, PdfValue.FromDictionary(style));
            widget.Set(KnownName.Border, PdfValue.FromArray(PdfArray.FromNumbers(null, [0])));
            if (FormBorder.Read(widget, hasColor) != plain)
            {
                return false;
            }

            widget.Set(KnownName.Border, PdfValue.FromArray(PdfArray.FromNumbers(null, [0, 0, width])));
            if (explicitWidth)
            {
                style.Set(KnownName.W, PdfValue.FromInteger(dash));
            }

            style.Set(KnownName.D, PdfValue.FromArray(dash < 0 ? new PdfArray(null) : PdfArray.FromNumbers(null, [dash])));
            foreach (var kind in Enum.GetValues<FormBorderStyle>())
            {
                var name = kind switch
                {
                    FormBorderStyle.Dashed => KnownName.D,
                    FormBorderStyle.Underline => KnownName.U,
                    FormBorderStyle.Beveled => KnownName.B,
                    FormBorderStyle.Inset => KnownName.I,
                    _ => KnownName.S,
                };
                style.Set(KnownName.S, PdfValue.FromName(name));
                var visible = hasColor || kind is FormBorderStyle.Beveled or FormBorderStyle.Inset;
                var border = new FormBorder(visible ? Math.Max(0, explicitWidth ? dash : width) : 0, kind, dash > 0 ? dash : DefaultDash);
                if (FormBorder.Read(widget, hasColor) != border)
                {
                    return false;
                }
            }

            return true;
        });
}
