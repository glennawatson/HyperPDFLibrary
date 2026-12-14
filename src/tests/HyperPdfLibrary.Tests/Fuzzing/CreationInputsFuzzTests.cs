// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Feeds generated profiles, patterns, table colours and attached files to document creation.</summary>
public sealed class CreationInputsFuzzTests
{
    /// <summary>The bytes of an ICC profile header.</summary>
    private const int HeaderLength = 128;

    /// <summary>Where the profile's colour space is named.</summary>
    private const int SpaceOffset = 16;

    /// <summary>Where the profile's signature sits.</summary>
    private const int SignatureOffset = 36;

    /// <summary>The most numbers in a generated matrix.</summary>
    private const int MostNumbers = 7;

    /// <summary>The numbers in a matrix.</summary>
    private const int MatrixNumbers = 6;

    /// <summary>The side of a generated image.</summary>
    private const int ImageSide = 4;

    /// <summary>The page size.</summary>
    private const int Page = 100;

    /// <summary>The bytes of an attached file.</summary>
    private static readonly byte[] Attached = [1];

    /// <summary>A colour profile is accepted only with the signature and a gray, RGB or CMYK space.</summary>
    [Test]
    public void ColourProfilesAreChecked()
    {
        var space = Gen.OneOf(Gen.Const("GRAY"), Gen.Const("RGB "), Gen.Const("CMYK"), Gen.Const("Lab "));
        var length = Gen.OneOf(Gen.Int[0, HeaderLength], Gen.Const(HeaderLength));
        Gen.Select(space, length, Gen.Bool).Sample(static (name, size, signed) =>
        {
            var profile = new byte[size];
            if (size == HeaderLength)
            {
                System.Text.Encoding.ASCII.GetBytes(name).CopyTo(profile, SpaceOffset);
                System.Text.Encoding.ASCII.GetBytes(signed ? "acsp" : "none").CopyTo(profile, SignatureOffset);
            }

            var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
            try
            {
                var added = PdfImageWriter.AddIccColorSpace(creator.Builder, profile);
                return added.Components > 0 && signed && name != "Lab ";
            }
            catch (ArgumentException)
            {
                return size < HeaderLength || !signed || name == "Lab ";
            }
        });
    }

    /// <summary>Patterns need a real shading, a cell with an area, finite steps and a six-number matrix.</summary>
    [Test]
    public void PatternsAreChecked()
    {
        var step = Gen.OneOf(Gen.Const(0F), Gen.Const(1F), Gen.Const(-1F), Gen.Const(float.NaN), Gen.Const(float.PositiveInfinity));
        var side = Gen.OneOf(Gen.Const(0F), Gen.Const(1F));
        Gen.Select(step, step, side, Gen.Single[0, 1].Array[0, MostNumbers], Gen.Bool).Sample(static (across, down, size, matrix, shaded) =>
        {
            var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
            var shadingRefused = Refuses(() => PdfPatternWriter.AddShadingPattern(creator.Builder, shaded ? creator.Builder.Reserve() : default, matrix));
            var tilingRefused = Refuses(() => PdfPatternWriter.AddTilingPattern(creator.Builder, new(0, 0, size, size), across, down, [], new(creator.Builder), matrix));
            var badMatrix = matrix.Length is not (0 or MatrixNumbers);
            var badCell = size == 0F || across == 0F || down == 0F || !float.IsFinite(across) || !float.IsFinite(down);
            return shadingRefused == (!shaded || badMatrix) && tilingRefused == (badCell || badMatrix);
        });
    }

    /// <summary>Shading rows keeps a cell's own colours and leaves the table alone when there is nothing to apply.</summary>
    /// <param name="cancellationToken">Cancels styling.</param>
    [Test]
    public void TableColoursFillOnlyWhatCellsLeaveOpen(CancellationToken cancellationToken)
    {
        var colour = Gen.OneOf(Gen.Const((PdfRgbColor?)null), Gen.Const((PdfRgbColor?)PdfRgbColor.White), Gen.Const((PdfRgbColor?)PdfRgbColor.Black));
        var cell = Gen.Select(colour, colour, static (fill, ink) => new PdfTableCell("x") { BackgroundColor = fill, TextColor = ink });
        var row = cell.Array[1, ImageSide].Select(static cells => new PdfTableRow(cells));
        Gen.Select(row.Array[0, ImageSide], colour, colour, colour).Sample((rows, header, body, text) =>
        {
            var table = new PdfFlowTable(rows);
            var shaded = table.WithRowShading(header, body, cancellationToken);
            var styled = table.WithStyle(new() { HeaderBackground = header, AlternatingBodyBackground = body, HeaderTextColor = text }, cancellationToken);
            var kept = rows.Index().All(entry => entry.Item.Cells.Index().All(own => Keeps(own.Item, styled.Rows[entry.Index].Cells[own.Index])));
            return kept && (header is not null || body is not null || ReferenceEquals(shaded, table));
        });
    }

    /// <summary>Images and associated files are added through the creator, a tag and a page.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImagesAndFilesAreAttached(CancellationToken cancellationToken)
    {
        var creator = new PdfDocumentCreator(new() { Title = "Files", Language = "en", Tagged = true });
        var jpeg = CodecTestImages.Jpeg(new byte[ImageSide * ImageSide], new(ImageSide, ImageSide), 1, cancellationToken);
        var image = creator.AddJpeg(jpeg, PdfImageOptions.Default);
        var element = creator.Tags!.AddElement(creator.Tags.Root, "P");
        var onElement = creator.AddAssociatedFile(element, new("element.bin", Attached));
        var canvas = creator.BeginPage(Page, Page);
        var onPage = canvas.AddAssociatedFile(new("page.bin", Attached));
        _ = canvas.Finish();
        using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);

        await Assert.That(image.Width).IsEqualTo(ImageSide);
        await Assert.That(onElement).IsNotEqualTo(onPage);
        await Assert.That(reopened.PageCount).IsEqualTo(1);
    }

    /// <summary>Tries an operation that may refuse its input.</summary>
    /// <param name="action">The operation.</param>
    /// <returns><see langword="true"/> when the input was refused.</returns>
    private static bool Refuses(Func<PdfObjectId> action)
    {
        try
        {
            return !action().IsValid;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    /// <summary>Checks that a cell's own colours survived styling.</summary>
    /// <param name="before">The cell as given.</param>
    /// <param name="after">The cell after styling.</param>
    /// <returns><see langword="true"/> when its own colours are unchanged.</returns>
    private static bool Keeps(PdfTableCell before, PdfTableCell after) =>
        (before.BackgroundColor is null || before.BackgroundColor == after.BackgroundColor)
        && (before.TextColor is null || before.TextColor == after.TextColor);
}
