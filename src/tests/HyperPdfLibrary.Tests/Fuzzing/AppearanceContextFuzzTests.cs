// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field, widget and form defaults used to draw an appearance.</summary>
public sealed class AppearanceContextFuzzTests
{
    /// <summary>The widget overrides an inherited alignment and a missing rectangle gives empty bounds.</summary>
    [Test]
    public void WidgetAndFieldTakePrecedenceOverFormDefaults() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, present) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var widget = new PdfDictionary(doc.Objects);
            var field = new PdfDictionary(doc.Objects);
            var form = new PdfDictionary(doc.Objects);
            form.Set(KnownName.Q, PdfValue.FromInteger(seed));
            var context = new AppearanceContext(doc.Objects, widget, field, default, default, present ? form : null, null);
            if (!context.Rect.IsEmpty || context.Alignment != (present ? seed : 0))
            {
                return false;
            }

            field.Set(KnownName.Q, PdfValue.FromInteger(seed + 1));
            if (context.Alignment != seed + 1)
            {
                return false;
            }

            field.Set(KnownName.MaxLen, PdfValue.FromInteger(-1));
            widget.Set(KnownName.Q, PdfValue.FromInteger(0));
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [seed, 0, seed + 1, 1])));
            var box = new FormBox(context.Rect.Left, context.Rect.Bottom, context.Rect.Width, context.Rect.Height);
            return context.Alignment == 0 && context.MaxLength == 0 && Math.Abs(box.Right - (seed + 1)) < float.Epsilon && Math.Abs(box.Top - 1) < float.Epsilon;
        });
}
