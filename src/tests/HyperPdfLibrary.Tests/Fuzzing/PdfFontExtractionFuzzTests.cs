// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks selection, naming and deduplication of embedded font-program streams.</summary>
public sealed class PdfFontExtractionFuzzTests
{
    /// <summary>The number of documents with different stored program bytes and font types.</summary>
    private const int Samples = 20;

    /// <summary>Two forms in an unsaved resource dictionary do not share an identity just because neither has a file object number.</summary>
    [Test]
    public void DirectFormsHaveIndependentResources() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (sample, atLimit) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var resources = new PdfDictionary(store);
            var forms = new PdfDictionary(store);
            resources.Set(KnownName.XObject, PdfValue.FromDictionary(forms));
            forms.Set(KnownName.A, Form(store, sample));
            forms.Set(KnownName.B, Form(store, (byte)(sample ^ 1)));
            forms.Set(KnownName.Type, PdfValue.FromInteger(sample));
            forms.Set(KnownName.Contents, PdfValue.FromStream(new(new(store), [])));
            var files = new List<PdfExtractedFile>();
            PdfFontExtraction.CollectFrom(null, 0, [], files, 0);
            PdfFontExtraction.CollectFrom(resources, 0, [], files, atLimit ? PdfFontExtraction.MaxFormDepth : 0);
            return atLimit ? files.Count == 0 : files.Count == 1 + 1 && files[0].Data.Single() == sample && files[^1].Data.Single() == (byte)(sample ^ 1);
        });

    /// <summary>Different font descriptors that share a program yield one file. A different program with the same font name gets a numbered name.</summary>
    /// <param name="cancellationToken">Cancels the page walk.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task NamesAndFilesFollowTheirProgramStreams(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.OneOf("FontFile", "FontFile2", "FontFile3"), Gen.Bool, Gen.Bool).SampleAsync(
            async (value, key, openType, named) =>
            {
                var body = $"Program{value}";
                var fontName = named ? "/BaseFont /Example" : string.Empty;
                var subtype = openType ? "/Subtype /OpenType" : string.Empty;
                var file = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 100 100] >>",
                    "<< /Type /Page /Parent 2 0 R /Resources << /Font << /A 5 0 R /B 5 0 R /C 6 0 R /D 0 >> >> >>",
                    "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F 5 0 R /G << /Type /Font >> /H << /Type /Font /DescendantFonts [0] >> >> >> >>",
                    $"<< /Type /Font {fontName} /FontDescriptor << /{key} 7 0 R >> >>",
                    $"<< /Type /Font {fontName} /DescendantFonts [<< /FontDescriptor << /{key} 8 0 R >> >>] >>",
                    $"<< {subtype} /Length {body.Length} >>\nstream\n{body}\nendstream",
                    $"<< {subtype} /Length {body.Length + 1} >>\nstream\n{body}!\nendstream");
                using var document = PdfDocumentReader.Open(file, null);
                var page = PdfFontExtraction.GetFonts(document, 0);
                var all = await PdfFontExtraction.GetFontsAsync(document, cancellationToken).ToArrayAsync(cancellationToken);

                // Stopping after the first file disposes the walk before it reaches the end.
                var first = await PdfFontExtraction.GetFontsAsync(document, cancellationToken).Take(1).ToArrayAsync(cancellationToken);
                await Assert.That(first.Length).IsEqualTo(1);
                var extension = key switch
                {
                    "FontFile" => ".t1",
                    "FontFile2" => ".ttf",
                    _ => openType ? ".otf" : ".cff",
                };
                var name = named ? "Example" : "font";
                string[] names = [$"{name}{extension}", $"{name}-2{extension}"];
                await Assert.That(page.Select(static f => f.Name).SequenceEqual(names)).IsTrue();
                await Assert.That(all.Select(static f => f.Name).SequenceEqual(names)).IsTrue();
                await Assert.That(Array.TrueForAll(all, static f => f.PageIndex == 0 && f.Kind == PdfExtractedFileKind.Font)).IsTrue();
                await Assert.That(Encoding.ASCII.GetString(all[0].Data)).IsEqualTo(body);
                await Assert.That(Encoding.ASCII.GetString(all[^1].Data)).IsEqualTo($"{body}!");
            },
            iter: Samples);

    /// <summary>Makes a direct form with one embedded TrueType program.</summary>
    /// <param name="store">The owning object store.</param>
    /// <param name="sample">The program bytes to extract.</param>
    /// <returns>The form stream.</returns>
    private static PdfValue Form(PdfObjectStore store, byte sample)
    {
        var descriptor = new PdfDictionary(store);
        descriptor.Set(KnownName.FontFile2, PdfValue.FromStream(new(new(store), [sample])));
        var font = new PdfDictionary(store);
        font.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        var fonts = new PdfDictionary(store);
        fonts.Set(KnownName.F, PdfValue.FromDictionary(font));
        var resources = new PdfDictionary(store);
        resources.Set(KnownName.Font, PdfValue.FromDictionary(fonts));
        var form = new PdfDictionary(store);
        form.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Form));
        form.Set(KnownName.Resources, PdfValue.FromDictionary(resources));
        return PdfValue.FromStream(new(form, []));
    }
}
