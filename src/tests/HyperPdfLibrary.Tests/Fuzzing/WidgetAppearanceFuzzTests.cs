// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks widget redraw and highlighting separately for each field type and permission.</summary>
public sealed class WidgetAppearanceFuzzTests
{
    /// <summary>The side of the test page in points.</summary>
    private const int Side = 28;

    /// <summary>Widget appearances use inherited fields and obey the form's request; tints obey editing rights independently.</summary>
    [Test]
    public void WidgetTypeControlsDrawing() => Gen.Select(Gen.Byte, Gen.UInt, Gen.Bool).Sample(static (alpha, rgb, listed) =>
    {
        var values = listed ? "/V (known)" : "/V (other)";
        WidgetCase[] fields =
        [
            new("/T (inline) /FT /Tx", true, true),
            new("/FT /Tx /Ff 1", true, false),
            new("/Parent << /FT /Tx >>", true, true),
            new("/Parent << /T (parent) >> /FT /Tx", true, true),
            new("/Parent << /T (empty) >>", false, false),
            new("/FT /Ch /Opt [(known)]", true, true),
            new($"/FT /Ch /Ff 131072 /Opt [(known)] {values}", true, true),
            new("/FT /Btn /Ff 65536", true, false),
            new("/FT /Btn", false, true),
            new("/FT /Sig", false, true),
        ];
        var tint = new PdfFormHighlight(rgb, alpha);
        foreach (var form in new[] { string.Empty, "/AcroForm << /NeedAppearances false >>", "/AcroForm << /NeedAppearances true >>" })
        {
            if (!CheckForm(fields, form, tint))
            {
                return false;
            }
        }

        return !PdfFormHighlight.None.IsVisible && PdfFormHighlight.Unpack(tint.Pack()) == tint && tint.IsVisible == (alpha != 0);
    });

    /// <summary>Checks a set of fields with the same form dictionary.</summary>
    /// <param name="fields">The widget cases.</param>
    /// <param name="form">Catalog entries.</param>
    /// <param name="tint">The overlay colour and opacity.</param>
    /// <returns>Whether the generated forms and tints match the field definitions.</returns>
    private static bool CheckForm(WidgetCase[] fields, string form, PdfFormHighlight tint)
    {
        var pdf = new RenderTestPdf(Side, Side) { CatalogEntries = form };
        var ids = fields.Select(field => pdf.AddObject($"<< /Subtype /Widget /Rect [1 1 25 25] {field.Entries} >>"));
        pdf.PageEntries = $"/Annots [{string.Join(' ', ids.Select(static id => $"{id} 0 R"))}]";
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var page = PdfDocumentPages.GetPage(document, 0);
        var cache = PdfDocumentRendering.GetRenderCache(document);
        var annotations = page.Dictionary.GetArray(KnownName.Annots)!;
        for (var i = 0; i < fields.Length; i++)
        {
            var context = new AnnotationContext(cache, page, annotations.GetDictionary(i)!);
            var drawn = AnnotationAppearances.Generate(context);
            if (drawn.HasValue != (fields[i].Drawn && form.Contains("true", StringComparison.Ordinal))
                || AnnotationTintAppearance.IsTinted(context) != fields[i].Editable)
            {
                return false;
            }

            var overlay = AnnotationTintAppearance.CreateTint(context, AppearanceRects.Read(context.Annotation), tint);
            if (overlay.RawLength == 0 || overlay.Dictionary.GetDictionary(KnownName.Resources) is null)
            {
                return false;
            }

            foreach (var mask in new[] { 0, -1 })
            {
                using var security = PdfSecurityHandler.CreateNew([], 0, default, mask, true, context.Annotation);
                context.Store.Security = security;
                if (AnnotationTintAppearance.IsTinted(context) != (mask != 0 && fields[i].Editable))
                {
                    return false;
                }
            }

            context.Store.Security = null;
        }

        return true;
    }

    /// <summary>A widget's field entries and the results with appearance generation and editing enabled.</summary>
    /// <param name="Entries">The field dictionary entries.</param>
    /// <param name="Drawn">Whether the value can supply the appearance.</param>
    /// <param name="Editable">Whether the widget takes a tint.</param>
    private sealed record WidgetCase(string Entries, bool Drawn, bool Editable);
}
