// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks single-line and multiline rich text appearances, including cached and stream-backed values.</summary>
public sealed class FormRichTextAppearanceFuzzTests
{
    /// <summary>The width and height of a widget with enough room for the generated text.</summary>
    private const int Side = 128;

    /// <summary>Only a multiline widget paints the second paragraph. Both value representations and the cache give the same operators.</summary>
    [Test]
    public void ValueStorageDoesNotChangeThePaintedText() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (multiline, styled, cached, extra) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var widget = new PdfDictionary(doc.Objects);
            widget.Set(KnownName.Rect, PdfValue.FromArray(PdfArray.FromNumbers(doc.Objects, [0, 0, Side + extra, Side])));
            widget.Set(KnownName.DA, PdfValue.FromString(styled ? "/Helv 0 Tf"u8.ToArray() : "/Helv 8 Tf"u8.ToArray()));
            var flags = PdfFieldFlags.RichTextOrRadiosInUnison | (multiline ? PdfFieldFlags.Multiline : default);
            var context = new AppearanceContext(doc.Objects, widget, widget, PdfFieldType.Text, flags, null, null) { Fonts = cached ? new PdfFontCache(null) : null, CancellationToken = budget.Token };
            var bytes = Encoding.UTF8.GetBytes($"<body><p style='text-align:{(styled ? "right" : "center")}'>Alpha</p><p></p>"
                + "<p style='font-family:monospace;text-decoration:underline'>Beta</p></body>");
            var key = doc.Objects.Names.Intern("RV"u8);
            var style = styled ? "font-size:9pt" : null;
            if (style is not null)
            {
                widget.Set(KnownName.DS, FormFieldBuilder.Text(doc.Objects, style));
            }

            var noValue = Paint(context);
            widget.Set(key, PdfValue.FromString(bytes));
            var first = Paint(context);
            var cachedRead = Paint(context);
            widget.Set(key, PdfValue.FromStream(new(new(doc.Objects), bytes)));
            var streamRead = Paint(context);
            return noValue.Length == 0 && first.Length > 0 && first.Contains("(Alpha) Tj", StringComparison.Ordinal) && first.Contains("(Beta) Tj", StringComparison.Ordinal) == multiline
                && FormRichText.GetDefaultStyleText(widget) == style && first == cachedRead && cachedRead == streamRead;
        });

    /// <summary>Reads the rich value and draws it, returning no operators for an unreadable value.</summary>
    /// <param name="context">The field, resources and widget.</param>
    /// <returns>The drawing operators.</returns>
    private static string Paint(in AppearanceContext context)
    {
        var text = default(RichText);
        try
        {
            return FormRichText.TryRead(context, ref text) ? Encoding.ASCII.GetString(FormRichTextAppearance.Create(context, ref text).DecodeToArray(context.CancellationToken)) : string.Empty;
        }
        finally
        {
            text.Dispose();
        }
    }
}
