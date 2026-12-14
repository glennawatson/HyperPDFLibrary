// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the optional text, colour and form resources of redaction overlays.</summary>
public sealed class OverlayWriterFuzzTests
{
    /// <summary>The number of generated appearances.</summary>
    private const int Samples = 96;

    /// <summary>A line wide enough to reach the repetition limit.</summary>
    private const float Wide = 9000;

    /// <summary>Marks sharing an overlay font need only one resource, even when their text repeats across regions.</summary>
    [Test]
    public void TextMarksShareAFontAndSkipDegenerateAreas() =>
        Gen.Select(Gen.OneOf(string.Empty, "X", "🙂"), Gen.Bool, Gen.OneOf(Gen.Byte, Gen.OneOf<byte>(0, 1)), Gen.OneOf(0F, 1F, Wide), Gen.OneOf(Enum.GetValues<PdfRedactionAlignment>())).Sample(
            static (text, repeat, height, width, alignment) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                OverlayWriter.Write(content, []);
                var automatic = (height & 1) == 0;
                uint? fill = repeat ? 0xFFFFFFU : 0U;
                if (automatic && !repeat)
                {
                    fill = null;
                }

                var appearance = new PdfRedactionAppearance(fill, text, repeat, automatic ? 0 : 1, repeat && automatic ? 1U : null, alignment);
                PdfRectangle region = new(0, 0, width, height);
                RedactMark mark = new(new(0, 0, [region, region], appearance), new(document.Objects));
                OverlayWriter.Write(content, [mark, mark]);
                var output = Encoding.ASCII.GetString([.. content.Appended]);
                var hasText = text.Length != 0;
                return content.Pending.Count == (hasText ? 1 : 0)
                    && output.Contains(" Tj", StringComparison.Ordinal) == (hasText && width > 0 && (height != 0 || !automatic))
                    && output.Contains("/Artifact BMC", StringComparison.Ordinal);
            },
            iter: Samples);

    /// <summary>A form overlay takes precedence over fill and text whether it is stored directly or indirectly.</summary>
    [Test]
    public void FormOverlayKeepsItsStreamAndReplacesText() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (indirect, hasBox, flat, size) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var dictionary = new PdfDictionary(store);
                if (hasBox)
                {
                    dictionary.Set(KnownName.BBox, PdfValue.FromArray(PdfArray.FromNumbers(store, [0, 0, flat ? 0 : size, flat ? 0 : size])));
                }

                var stream = PdfValue.FromStream(new(dictionary, []));
                var annotation = new PdfDictionary(store);
                annotation.Set(store.Names.Intern("RO"u8), indirect ? PdfValue.FromReference(StoreEditing.Add(store, stream)) : stream);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                PdfRectangle region = new(1, 1, size + 1, size + 1);
                OverlayWriter.Write(content, [new(new(0, 0, [region], PdfRedactionAppearance.Black with { OverlayText = "Ignored" }), annotation)]);
                var resource = content.Pending.Single();
                var output = Encoding.ASCII.GetString([.. content.Appended]);
                return resource.Category == KnownName.XObject && resource.Value.IsReference == indirect
                    && output.Contains(" Do", StringComparison.Ordinal) && !output.Contains("Ignored", StringComparison.Ordinal);
            },
            iter: Samples);
}
