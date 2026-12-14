// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Syntax;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the small values and helpers document creation is built from.</summary>
public sealed class CreationPartsFuzzTests
{
    /// <summary>The most characters in a generated key or name.</summary>
    private const int MostCharacters = 6;

    /// <summary>The most bytes of generated stream data.</summary>
    private const int MostBytes = 400;

    /// <summary>A name longer than any fixed buffer a type name is matched in.</summary>
    private const int LongName = 40;

    /// <summary>The height of an image twice as tall as it is wide.</summary>
    private const int Twice = 2;

    /// <summary>The bytes of an attached file.</summary>
    private static readonly byte[] Attached = [1];

    /// <summary>Custom document information is written for plain keys and refused for standard or delimiter keys.</summary>
    /// <param name="cancellationToken">Cancels sampling.</param>
    [Test]
    public void CustomInformationKeysAreChecked(CancellationToken cancellationToken)
    {
        var key = Gen.OneOf(
            Gen.Char["Key ([/%#é"].Array[1, MostCharacters].Select(static characters => new string(characters)),
            Gen.OneOf(Gen.Const("Title"), Gen.Const("Author"), Gen.Const("Producer"), Gen.Const("Source")));
        key.Sample(name =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var options = new PdfDocumentCreatorOptions { CustomInfo = new Dictionary<string, string>(StringComparer.Ordinal) { [name] = "value" } };
            try
            {
                var creator = new PdfDocumentCreator(options);
                _ = creator.BeginPage(1, 1).Finish();
                using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);
                return reopened.PageCount == 1;
            }
            catch (ArgumentException)
            {
                return name.AsSpan().ContainsAny(" ([/%#é") || name is "Title" or "Author" or "Producer";
            }
        });
    }

    /// <summary>A stream is compressed only when that makes it smaller.</summary>
    [Test]
    public void StreamsAreCompressedWhenSmaller() =>
        Gen.OneOf(Gen.Byte.Array[0, MostBytes], Gen.Int[0, MostBytes].Select(static count => new byte[count])).Sample(static data =>
        {
            var stream = CreatedStreams.CompressIfSmaller(new(null), data);
            var compressed = stream.Dictionary.Get(KnownName.Filter) != default;
            return compressed ? stream.RawLength < data.Length : stream.RawLength == data.Length;
        });

    /// <summary>A structure type is accepted when it is standard or a numbered heading.</summary>
    [Test]
    public void StructureTypeNamesAreChecked()
    {
        var digits = Gen.Int[1, LongName].Select(static count => $"H{new string('1', count)}");
        var letters = Gen.Int[1, LongName].Select(static count => new string('Q', count));
        Gen.Select(Gen.OneOf(digits, letters, Gen.Const("P"), Gen.Const("H1"), Gen.Const("Div")), Gen.Bool).Sample(static (type, allowsPdf20) =>
        {
            try
            {
                return PdfTagTypeNames.Validate(type, allowsPdf20) != PdfStructureType.Unknown;
            }
            catch (ArgumentException)
            {
                return !allowsPdf20 || type[0] == 'Q';
            }
        });
    }

    /// <summary>A name longer than any fixed type is accepted as a numbered heading and refused as anything else.</summary>
    [Test]
    public void LongStructureTypeNamesAreOnlyHeadings() =>
        Gen.Int[LongName, LongName + LongName].Sample(static count =>
        {
            try
            {
                string unknown = new('Q', count);
                _ = PdfTagTypeNames.Validate(unknown, true);
                return false;
            }
            catch (ArgumentException)
            {
                return PdfTagTypeNames.Validate($"H{new string('1', count)}", true) == PdfStructureType.NumberedHeading;
            }
        });

    /// <summary>A tree added to an open document takes its version from the file, and older versions count as PDF 1.4.</summary>
    [Test]
    public void OpenDocumentsGiveTheirVersion() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick("1.4", "1.7", "2.0"))).Sample(static version =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            store.Version = version;
            var expected = version switch
            {
                "2.0" => PdfHeaderVersion.Pdf20,
                "1.7" => PdfHeaderVersion.Pdf17,
                _ => PdfHeaderVersion.Pdf14,
            };
            return PdfTagAttributes.OutputVersion(new PdfObjectStoreSink(store)) == expected;
        });

    /// <summary>A name escape is decoded only when both its digits are hexadecimal.</summary>
    [Test]
    public void NameEscapesNeedTwoHexDigits() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick("#41", "#G1", "#1G", "#4")), Gen.Char['a', 'z'].Array[0, MostBytes]))
            .Sample(static (escape, letters) =>
            {
                var raw = Encoding.ASCII.GetBytes($"{new string(letters)}{escape}");
                var decoded = new byte[raw.Length];
                var length = PdfStringDecoder.DecodeName(raw, decoded);
                var expected = escape == "#41" ? $"{new string(letters)}A" : $"{new string(letters)}{escape}";
                return Encoding.ASCII.GetString(decoded, 0, length) == expected;
            });

    /// <summary>Attached files, images, templates, columns and tag options keep what they are given.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SmallValuesKeepWhatTheyAreGiven()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var attached = creator.AddAssociatedFile(new("data.bin", Attached));
        var empty = new PdfCreatedImage(attached, 0, 1);
        var tall = new PdfCreatedImage(attached, 1, Twice);
        var template = new PdfPageTemplate { FirstPageFooter = PdfPageBand.Of(), DifferentFirstPage = true };
        template.Validate();
        var plain = PdfTableColumn<int>.Formatted("Number", static value => value, "N1", null);
        var local = PdfTableColumn<int>.Formatted("Number", static value => value, "N1", CultureInfo.InvariantCulture);
        var options = new PdfTagOptions(PdfTagOptions.Default, PdfListNumbering.Decimal);
        var (_, _, _, _, _, _, _, _, numbering) = options;

        await Assert.That(empty.AspectRatio).IsEqualTo(0F);
        await Assert.That(tall.AspectRatio).IsEqualTo((float)Twice);
        await Assert.That(plain.Header).IsEqualTo(local.Header);
        await Assert.That(numbering).IsEqualTo(PdfListNumbering.Decimal);
    }
}
