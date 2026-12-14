// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the counts and values imported into real form fields through the two interchange formats.</summary>
public sealed class InterchangeImporterFuzzTests
{
    /// <summary>Unknown fields are skipped. A known field in a form document retains the generated text when exported again.</summary>
    [Test]
    public void KnownFieldsSurviveImportAndExport() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (suffix, fdf, form) =>
        {
            const string Notes = "Notes";
            var text = $"Note {suffix}";
            using var document = PdfDocumentReader.Open(form ? FormSamples.CreateRichForm() : TestPdf.Create(1), null);
            var data = new PdfInterchangeData();
            data.Fields.Add(new(Notes, [text]));
            data.Fields.Add(new("Unknown.Leaf", [text]));
            data.Fields.Add(new("Unknown.More", [text]));
            var result = fdf ? PdfInterchange.ImportFdf(document, FdfWriter.Write(data)) : PdfInterchange.ImportXfdf(document, XfdfWriter.Write(data));
            if (result.FieldsApplied != (form ? 1 : 0) || result.FieldsSkipped != data.Fields.Count - result.FieldsApplied)
            {
                return false;
            }

            var fields = PdfInterchange.Export(document, PdfInterchangeContent.Fields).Fields;
            return form ? fields.Single(static field => field.Name == Notes).Value == text : fields.Count == 0;
        });

    /// <summary>Only supported annotations on a valid page are added. Re-importing one with the same name replaces its old contents.</summary>
    [Test]
    public void ReimportReplacesTheNamedAnnotation() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, negative) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var page = PdfDocumentPages.GetPage(document, 0);
            _ = PdfPageAnnotations.SetArray(document.Objects, page, new(document.Objects, [PdfValue.Null]));
            var data = new PdfInterchangeData();
            var annotation = new PdfInterchangeAnnotation("Text") { Name = $"note-{value}", Contents = "initial", Justification = value, CreationDate = DateTimeOffset.UnixEpoch, IsOpen = true };
            data.Annotations.Add(annotation);
            data.Annotations.Add(new("Text") { Page = negative ? -1 : document.PageCount });
            data.Annotations.Add(new("Unsupported"));
            var first = PdfInterchange.Import(document, data);
            annotation.Contents = $"replaced-{value}";
            var second = PdfInterchange.Import(document, data);
            var result = PdfInterchange.Export(document, PdfInterchangeContent.Annotations).Annotations.Single();
            const int Skipped = 2;
            return first == new PdfInterchangeImportResult(0, 0, 1, 0, Skipped) && second == new PdfInterchangeImportResult(0, 0, 0, 1, Skipped)
                && result.Name == annotation.Name && result.Contents == annotation.Contents && result.Justification == value
                && result.CreationDate == annotation.CreationDate && result.IsOpen == true;
        });
}
