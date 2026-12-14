// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Takes pictures of every stored form and font programs of every kind out of documents made for it.</summary>
public sealed class ExtractionFuzzTests
{
    /// <summary>The most bytes of a picture or font program.</summary>
    private const int MostBytes = 200;

    /// <summary>The number of documents.</summary>
    private const int Samples = 600;

    /// <summary>The side of a picture in pixels.</summary>
    private const int Side = 8;

    /// <summary>The filters a picture may name, the last none.</summary>
    private static readonly string?[] Filters = ["DCTDecode", "DCT", "JPXDecode", "JBIG2Decode", "CCITTFaxDecode", "CCF", "FlateDecode", null];

    /// <summary>The keys a font program may be stored under.</summary>
    private static readonly KnownName[] ProgramKeys = [KnownName.FontFile, KnownName.FontFile2, KnownName.FontFile3];

    /// <summary>A picture is taken out as a file or left out, whatever it claims to hold.</summary>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task APictureOfAnyFilterIsTakenOrLeftOut(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[0, Filters.Length - 1], Gen.Byte.Array[0, MostBytes], Gen.Bool).SampleAsync(
            async (filter, data, stencil) =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var dictionary = new PdfDictionary(creator.Sink.Owner);
                dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.XObject));
                dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Image));
                dictionary.Set(KnownName.Width, PdfValue.FromInteger(Side));
                dictionary.Set(KnownName.Height, PdfValue.FromInteger(Side));
                if (stencil)
                {
                    dictionary.Set(KnownName.ImageMask, PdfValue.FromBoolean(true));
                }
                else
                {
                    dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
                    dictionary.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(Side));
                }

                if (Filters[filter] is { } name)
                {
                    dictionary.Set(KnownName.Filter, PdfValue.FromName(creator.Sink.Names.Intern(name)));
                }

                var id = creator.Sink.Add(PdfValue.FromStream(new(dictionary, data)));
                using (var canvas = creator.BeginPage(Side, Side))
                {
                    canvas.DrawImage(new(id, Side, Side), 0F, 0F, Side, Side);
                    _ = canvas.Finish();
                }

                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                var count = 0;
                await foreach (var file in PdfImageExtraction.GetImagesAsync(document, cancellationToken))
                {
                    count += file.Kind == PdfExtractedFileKind.Image ? 1 : 0;
                }

                return count <= 1;
            },
            iter: Samples);

    /// <summary>A font program is written once, with the extension of its kind.</summary>
    [Test]
    public void AFontProgramTakesTheExtensionOfItsKind() =>
        Gen.Select(Gen.Int[0, ProgramKeys.Length - 1], Gen.Bool, Gen.Byte.Array[0, MostBytes]).Sample(
            static (key, openType, data) =>
            {
                var program = new PdfDictionary(null);
                if (openType)
                {
                    program.Set(KnownName.Subtype, PdfValue.FromName(KnownName.OpenType));
                }

                var descriptor = new PdfDictionary(null);
                descriptor.Set(ProgramKeys[key], PdfValue.FromStream(new(program, data)));
                var font = new PdfDictionary(null);
                font.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
                var fonts = new PdfDictionary(null);
                fonts.Set(KnownName.F, PdfValue.FromDictionary(font));
                var resources = new PdfDictionary(null);
                resources.Set(KnownName.Font, PdfValue.FromDictionary(fonts));
                List<PdfExtractedFile> files = [];
                PdfFontExtraction.CollectFrom(resources, 0, [], files, 0);
                var expected = ProgramKeys[key] switch
                {
                    KnownName.FontFile => ".t1",
                    KnownName.FontFile2 => ".ttf",
                    _ => openType ? ".otf" : ".cff",
                };
                return files.Count == 1 && files[0].Name.EndsWith(expected, StringComparison.Ordinal);
            },
            iter: Samples);
}
