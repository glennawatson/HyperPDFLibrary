// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks icon and caption visibility independently of the button's font and border.</summary>
public sealed class FormPushButtonAppearanceFuzzTests
{
    /// <summary>The position at which both parts cover the entire button.</summary>
    private const int Overlay = 6;

    /// <summary>A button with room for a caption on either axis.</summary>
    private const int Side = 64;

    /// <summary>A long caption shrinks to the minimum when the appearance does not specify a size.</summary>
    [Test]
    public void CaptionShrinksOnlyWhenTheSizeIsAutomatic() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (explicitSize, extra) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var widget = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, Side, Side])));
            widget.Set(KnownName.DA, PdfValue.FromString(explicitSize ? "/Helv 7 Tf"u8.ToArray() : "/Helv 0 Tf"u8.ToArray()));
            var mk = new PdfDictionary(doc.Objects);
            mk.Set(KnownName.CA, PdfValue.FromString(Encoding.ASCII.GetBytes(new string('W', Side + extra))));
            widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
            var context = new AppearanceContext(doc.Objects, widget, widget, PdfFieldType.PushButton, default, null, null);
            var content = Encoding.ASCII.GetString(FormPushButtonAppearance.Create(context).DecodeToArray());
            return content.Contains(explicitSize ? " 7 Tf" : " 4 Tf", StringComparison.Ordinal);
        });

    /// <summary>A user-supplied icon is drawn only if the position includes an icon and its transformed box has area.</summary>
    [Test]
    public void PositionsDrawOnlyTheirSelectedParts() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (fitToBounds, caption, tilted, extra) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var widget = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, Side + extra, Side])));
            var mk = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
            if (caption)
            {
                mk.Set(KnownName.CA, PdfValue.FromString("Label"u8.ToArray()));
            }

            var fit = new PdfDictionary(doc.Objects);
            fit.Set(doc.Objects.Names.Intern("FB"u8), PdfValue.FromBoolean(fitToBounds));
            mk.Set(doc.Objects.Names.Intern("IF"u8), PdfValue.FromDictionary(fit));
            var icon = new PdfDictionary(doc.Objects);
            if (tilted)
            {
                icon.Set(KnownName.Matrix, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 1, -1, 0, 1, 1])));
            }

            mk.Set(KnownName.I, PdfValue.FromStream(new(icon, [])));
            var context = new AppearanceContext(doc.Objects, widget, widget, PdfFieldType.PushButton, default, null, null) { CancellationToken = budget.Token };
            foreach (var valid in new[] { false, true })
            {
                icon.Set(KnownName.BBox, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, 1, valid ? 1 : 0])));
                for (var position = -1; position <= Overlay + 1; position++)
                {
                    mk.Set(doc.Objects.Names.Intern("TP"u8), PdfValue.FromInteger(position));
                    var data = FormPushButtonAppearance.Create(context).DecodeToArray(budget.Token);
                    var content = Encoding.ASCII.GetString(data);
                    var drawsIcon = valid && position is > 0 and <= Overlay;
                    var drawsCaption = caption && position != 1;
                    if (content.Contains("/Icon Do", StringComparison.Ordinal) != drawsIcon || content.Contains("(Label) Tj", StringComparison.Ordinal) != drawsCaption)
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>Missing characteristics or a border filling the entire button leave no label or icon operators.</summary>
    [Test]
    public void EmptyDrawingAreaHasNoContents() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (narrow, missing) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var widget = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, narrow ? 1 : Side, narrow ? Side : 1])));
            var mk = new PdfDictionary(doc.Objects);
            mk.Set(KnownName.BC, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0])));
            mk.Set(KnownName.CA, PdfValue.FromString("Label"u8.ToArray()));
            if (!missing)
            {
                widget.Set(KnownName.MK, PdfValue.FromDictionary(mk));
            }

            var context = new AppearanceContext(doc.Objects, widget, widget, default, default, null, null) { CancellationToken = budget.Token };
            var content = FormPushButtonAppearance.Create(context).DecodeToArray(budget.Token);
            return content.AsSpan().IndexOf("Tj"u8) < 0 && content.AsSpan().IndexOf(" Do"u8) < 0;
        });
}
