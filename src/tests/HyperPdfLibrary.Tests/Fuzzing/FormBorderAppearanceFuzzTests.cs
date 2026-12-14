// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which parts of a widget can be painted for absent, invalid or usable colours.</summary>
public sealed class FormBorderAppearanceFuzzTests
{
    /// <summary>Invalid colours produce no paint, while a missing bevel colour falls back to the background or neutral grey.</summary>
    [Test]
    public void PaintsOnlyUsableDeviceColors() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (circle, missing, extra) =>
        {
            const int side = 20;
            foreach (var style in Enum.GetValues<FormBorderStyle>())
            {
                var frame = new FormFrame(side + extra, side, 0, new(1, style, 1));
                foreach (var color in new PdfArray?[] { null, PdfArray.FromNumbers(null, [1, 1]), PdfArray.FromNumbers(null, [1]) })
                {
                    var mk = missing ? null : new PdfDictionary(null);
                    if (color is not null)
                    {
                        mk?.Set(KnownName.BG, PdfValue.FromArray(color));
                    }

                    var builder = default(PdfContentBuilder);
                    try
                    {
                        FormBorderAppearance.Paint(ref builder, frame, mk, circle);
                        var ops = Encoding.ASCII.GetString(builder.WrittenSpan).Split('\n');
                        var raised = style is FormBorderStyle.Beveled or FormBorderStyle.Inset;
                        var usable = missing || color is null || color.Count == 1;
                        var filled = !missing && color?.Count == 1;
                        var halves = raised && usable ? 1 + 1 : 0;
                        if (ops.Count(static op => op == "S") != (circle ? halves : 0)
                            || ops.Count(static op => op == "f") != (filled ? 1 : 0) + (circle ? 0 : halves))
                        {
                            return false;
                        }
                    }
                    finally
                    {
                        builder.Dispose();
                    }
                }
            }

            return true;
        });
}
