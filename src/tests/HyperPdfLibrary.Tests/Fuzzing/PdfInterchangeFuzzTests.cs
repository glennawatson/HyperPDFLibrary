// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field and annotation interchange through FDF and XFDF against the original values.</summary>
public sealed class PdfInterchangeFuzzTests
{
    /// <summary>The sample annotations occupy two pages.</summary>
    private const int Pages = 2;

    /// <summary>How many different inputs to convert through every document entry point.</summary>
    private const int Samples = 12;

    /// <summary>Importing named annotations twice replaces them rather than appending duplicates.</summary>
    [Test]
    public void AnnotationImportsReplaceByName() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (fdf, value) =>
            {
                using var original = PdfDocumentReader.Open(TestPdf.Create(Pages), null);
                InterchangeSamples.AddAnnotations(original);
                var document = PdfInterchange.Export(original, PdfInterchangeContent.All);
                var title = $"Review {value:X2}";
                foreach (var annotation in document.Annotations)
                {
                    annotation.Title = title;
                }

                using var copy = PdfDocumentReader.Open(TestPdf.Create(Pages), null);
                var inserted = PdfInterchange.Import(copy, document);
                var bytes = fdf ? PdfInterchange.ExportFdf(copy) : PdfInterchange.ExportXfdf(copy);
                var replaced = fdf ? PdfInterchange.ImportFdf(copy, bytes) : PdfInterchange.ImportXfdf(copy, bytes);
                var exported = PdfInterchange.Export(copy, PdfInterchangeContent.Annotations);
                return inserted.AnnotationsAdded == document.Annotations.Count && inserted.AnnotationsSkipped == 0
                    && replaced.AnnotationsReplaced == inserted.AnnotationsAdded && replaced.AnnotationsAdded == 0
                    && exported.Annotations.Count == document.Annotations.Count && exported.Annotations.TrueForAll(item => item.Title == title);
            },
            iter: Samples);

    /// <summary>A fields-only export carries the form's values but never includes an annotation.</summary>
    [Test]
    public void FieldSelectionMatchesBothFormats() =>
        Gen.Bool.Sample(
            static fields =>
            {
                using var form = PdfDocumentReader.Open(FormSamples.CreateRichForm(), null);
                var selection = fields ? PdfInterchangeContent.Fields : PdfInterchangeContent.None;
                var originals = PdfInterchange.Export(form, selection);
                var fdf = FdfReader.Read(PdfInterchange.ExportFdf(form, selection), PdfInterchangeOptions.Default);
                var xfdf = XfdfReader.Read(PdfInterchange.ExportXfdf(form, selection), PdfInterchangeOptions.Default);
                return (originals.Fields.Count != 0) == fields && fdf.Fields.Count == originals.Fields.Count
                    && xfdf.Fields.Count == fdf.Fields.Count && fdf.Annotations.Count == 0 && xfdf.Annotations.Count == 0
                    && originals.Fields.TrueForAll(item => fdf.Fields.Exists(found => found.Name == item.Name && found.Values.SequenceEqual(item.Values))
                        && xfdf.Fields.Exists(found => found.Name == item.Name && found.Values.SequenceEqual(item.Values)));
            },
            iter: Samples);

    /// <summary>Names and values with XML and PDF delimiters round-trip through the byte and stream APIs.</summary>
    [Test]
    public void HierarchicalFieldsPreserveValues() =>
        Gen.Select(Gen.Byte, Gen.UInt).Sample(static (letter, flags) =>
        {
            var name = $"group{letter:X2}.item";
            var text = $"字&lt;[({letter:X2})]&";
            var data = new PdfInterchangeData { FileHref = $"drawing{letter:X2}.pdf" };
            var field = new PdfInterchangeField(name, [text, "second"]) { Flags = flags };
            data.Fields.Add(field);
            using var stream = new MemoryStream();
            XfdfWriter.Write(data, stream);
            var xmlBytes = stream.ToArray();
            stream.Position = 0;
            var xml = XfdfReader.Read(stream, PdfInterchangeOptions.Default);
            var binary = FdfReader.Read(FdfWriter.Write(data));
            return XfdfWriter.Write(data).AsSpan().SequenceEqual(xmlBytes)
                && xml.FileHref == data.FileHref && binary.FileHref == data.FileHref
                && xml.Fields.Single().Name == name && xml.Fields[0].Values.SequenceEqual(field.Values)
                && binary.Fields.Single().Name == name && binary.Fields[0].Values.SequenceEqual(field.Values) && binary.Fields[0].Flags == flags;
        });
}
