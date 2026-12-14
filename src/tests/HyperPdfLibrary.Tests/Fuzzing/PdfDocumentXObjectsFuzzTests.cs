// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.XObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks alternate image selection and external page references through a document.</summary>
public sealed class PdfDocumentXObjectsFuzzTests
{
    /// <summary>The object number of the main stream in each sample.</summary>
    private const int Main = 4;

    /// <summary>The object number of the alternate image.</summary>
    private const int Alternate = 5;

    /// <summary>The reference whose page selector is a real number.</summary>
    private const int FractionalPage = 6;

    /// <summary>The reference whose page index cannot be represented.</summary>
    private const int OversizedPage = 7;

    /// <summary>The number of document samples per property.</summary>
    private const int Samples = 100;

    /// <summary>Invalid, repeated and self references never change which image prints.</summary>
    [Test]
    public void OnlyDistinctImagesCanBePrintingDefaults() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (print, optional) =>
            {
                var group = optional ? "/OC << /Type /OCG >>" : string.Empty;
                var entries = $"/Alternates [null << >> << /Image 4 0 R >> << /Image 6 0 R >> << /Image 5 0 R /DefaultForPrinting {(print ? "true" : "false")} {group} >> << /Image 5 0 R >>]";
                using var document = StructureDocuments.Open(
                    string.Empty,
                    MiniPdf.Stream($"/Subtype /Image {entries}", "x"),
                    MiniPdf.Stream("/Subtype /Image", "y"),
                    MiniPdf.Stream("/Subtype /Form", string.Empty));
                var image = Stream(document, Main);
                var other = Stream(document, Alternate);
                var result = PdfDocumentXObjects.GetImageAlternates(document, image).Single();
                return result.Image == other && result.DefaultForPrinting == print && (result.OptionalContent is not null) == optional
                    && PdfDocumentXObjects.SelectImage(document, image, PdfImageUse.Screen) == image
                    && PdfDocumentXObjects.SelectImage(document, image, PdfImageUse.Print) == (print ? other : image)
                    && PdfDocumentXObjects.GetImageAlternates(document, other).Length == 0
                    && PdfDocumentXObjects.GetReference(document, other) is null;
            },
            iter: Samples);

    /// <summary>Page references preserve representable integer indices, labels and the two independent identifier strings.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReferencesKeepPageSelectorsAndIdentifiers() =>
        Gen.Select(Gen.OneOf(Gen.Int, Gen.OneOf(-1, 0, int.MaxValue)), FuzzInputs.Bytes, Gen.Bool).SampleAsync(
            static async (index, id, url) =>
            {
                var file = url ? "<< /FS /URL /F (target) >>" : "(target)";
                var hex = Convert.ToHexString(id);
                var page = index.ToString(CultureInfo.InvariantCulture);
                using var document = StructureDocuments.Open(
                    string.Empty,
                    Form($"/F {file} /Page {page} /ID [<{hex}> (x)]"),
                    Form($"/Page (label) /ID [false <{hex}>]"),
                    Form("/Page 0.5 /ID []"),
                    Form("/Page 2147483648"));
                var proxy = Stream(document, Main);
                var reference = PdfDocumentXObjects.GetReference(document, proxy)!;
                var label = PdfDocumentXObjects.GetReference(document, Stream(document, Alternate))!;
                var fractional = PdfDocumentXObjects.GetReference(document, Stream(document, FractionalPage))!;
                var large = PdfDocumentXObjects.GetReference(document, Stream(document, OversizedPage))!;
                await Assert.That(reference.FileName).IsEqualTo("target");
                await Assert.That(reference.IsUrl).IsEqualTo(url);
                await Assert.That(reference.Proxy).IsSameReferenceAs(proxy);
                await Assert.That(reference.PageIndex).IsEqualTo(index < 0 ? (int?)null : index);
                await Assert.That(reference.PageLabel).IsNull();
                await Assert.That(reference.PermanentId!.SequenceEqual(id)).IsTrue();
                await Assert.That(reference.ChangingId.AsSpan().SequenceEqual("x"u8)).IsTrue();
                await Assert.That(label.PageIndex).IsNull();
                await Assert.That(label.PageLabel).IsEqualTo("label");
                await Assert.That(label.PermanentId).IsNull();
                await Assert.That(label.ChangingId!.SequenceEqual(id)).IsTrue();
                await Assert.That(fractional.PageIndex).IsNull();
                await Assert.That(large.PageIndex).IsNull();
            },
            iter: Samples);

    /// <summary>Builds a form stream with the specified external reference entries.</summary>
    /// <param name="entries">The reference dictionary entries.</param>
    /// <returns>The stream object body.</returns>
    private static string Form(string entries) => MiniPdf.Stream($"/Subtype /Form /Ref << {entries} >>", string.Empty);

    /// <summary>Gets a stream by its object number.</summary>
    /// <param name="document">The sample document.</param>
    /// <param name="number">The stream object number.</param>
    /// <returns>The resolved stream.</returns>
    private static PdfStream Stream(PdfDocument document, int number) => StoreReading.GetObject(document.Objects, new(number, 0)).AsStream()!;
}
