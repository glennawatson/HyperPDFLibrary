// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that appearance generation, popups and accessibility summaries read the same rich value.</summary>
public sealed class PdfRichTextFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 24;

    /// <summary>The generated XHTML contains two paragraphs.</summary>
    private const int Paragraphs = 2;

    /// <summary>The text shown when rich content cannot be read.</summary>
    private const string Fallback = "fallback";

    /// <summary>PDF strings and streams agree on paragraph text and on which styles occur.</summary>
    [Test]
    public void StringsAndStreamsYieldTheSameTextAndStyles() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (stream, decorated, size) =>
            {
                using var doc = FormTestPdf.Open(FormTestPdf.Helvetica, "/FT /Tx /T (Rich) /Ff 33558528 /V (fallback)");
                var field = FormTestPdf.Annotation(doc);
                using var budget = FuzzInputs.Budget();
                var title = string.Create(CultureInfo.InvariantCulture, $"Title {size}");
                var decoration = decorated ? "underline line-through" : "none";
                var style = string.Create(CultureInfo.InvariantCulture, $"font:{(decorated ? "italic bold" : "normal")} {size + 1}pt Times; text-decoration:{decoration}; color:#ab3");
                var xml = $"<body xmlns=\"http://www.w3.org/1999/xhtml\"><p style=\"{style}\">{title}</p><p> A &amp; B </p></body>";
                var data = stream ? PdfValue.FromStream(new(new(doc.Objects), Encoding.UTF8.GetBytes(xml))) : PdfValue.FromString(PdfText.Encode(xml));
                var key = doc.Objects.Names.Intern("RV"u8);
                field.Set(key, data);
                field.Set(KnownName.RC, data);
                field.Set(KnownName.Contents, PdfValue.FromString(PdfText.Encode(Fallback)));
                if (decorated)
                {
                    field.Set(KnownName.DS, PdfValue.FromString("text-align:right; color:blue"u8.ToArray()));
                }

                var summary = PdfFormRichValues.Describe(field, budget.Token)!;
                var expected = $"{title}\nA & B";
                var form = PdfDocumentForms.GetForm(doc);
                if (summary.PlainText != expected || summary.ParagraphCount != Paragraphs || summary.Bold != decorated || summary.Italic != decorated
                    || summary.StrikeOut != decorated || summary.Underline != decorated || PdfRichText.GetPlainText(xml) != expected || PdfRichText.GetPopupText(field) != expected
                    || !PdfFormEditing.RegenerateAppearance(form, 0, FormTestPdf.Widget, budget.Token))
                {
                    return false;
                }

                var first = FormTestPdf.Content(doc);
                return PdfFormEditing.RegenerateAppearance(form, 0, FormTestPdf.Widget) && first == FormTestPdf.Content(doc) && first.Contains(" Tf", StringComparison.Ordinal);
            },
            iter: Samples);

    /// <summary>Malformed or missing rich text leaves the fallback and never invents a style summary.</summary>
    [Test]
    public void MalformedMarkupFallsBackToContents() =>
        Gen.Select(Gen.OneOf("<p>", "<!DOCTYPE body><body/>", "<body><p></body>"), Gen.Bool).Sample(static (xml, stream) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var budget = FuzzInputs.Budget();
            var field = new PdfDictionary(doc.Objects);
            if (PdfFormRichValues.Describe(new(null), budget.Token) is not null || PdfRichText.GetPopupText(field) is not null || PdfFormRichValues.Describe(field, budget.Token) is not null)
            {
                return false;
            }

            var value = stream ? PdfValue.FromStream(new(new(doc.Objects), Encoding.UTF8.GetBytes(xml))) : PdfValue.FromString(PdfText.Encode(xml));
            field.Set(KnownName.Contents, PdfValue.FromString(PdfText.Encode(Fallback)));
            field.Set(KnownName.RC, value);
            field.Set(doc.Objects.Names.Intern("RV"u8), value);
            return PdfFormRichValues.Describe(field, budget.Token) is null && PdfRichText.GetPopupText(field) == Fallback && PdfRichText.GetPlainText(xml) is null;
        });
}
