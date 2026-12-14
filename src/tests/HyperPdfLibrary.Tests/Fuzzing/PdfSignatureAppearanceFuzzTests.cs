// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Draws visible signatures of every size with any mix of text and picture.</summary>
public sealed class PdfSignatureAppearanceFuzzTests
{
    /// <summary>The number of generated signatures; each is signed for real.</summary>
    private const int Samples = 60;

    /// <summary>The bytes of one pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The largest side of a picture.</summary>
    private const int LargestPicture = 12;

    /// <summary>The smallest side of a box.</summary>
    private const int SmallestSide = 8;

    /// <summary>The largest side of a box.</summary>
    private const int LargestSide = 260;

    /// <summary>The corner of the box.</summary>
    private const int Corner = 10;

    /// <summary>The size of a long line, which must be shrunk to fit.</summary>
    private const int LongLine = 200;

    /// <summary>The object number of the simple font.</summary>
    private const int SimpleFont = 4;

    /// <summary>The object number of the composite font.</summary>
    private const int CompositeFont = 5;

    /// <summary>An object number the file does not have.</summary>
    private const int MissingFont = 200;

    /// <summary>The text drawn in the box.</summary>
    private enum Text
    {
        /// <summary>The lines the signature writes about itself.</summary>
        Automatic = 0,

        /// <summary>No text.</summary>
        None = 1,

        /// <summary>The caller's short lines.</summary>
        Short = 2,

        /// <summary>A line too long for the box.</summary>
        Long = 3,

        /// <summary>More lines than the box is tall.</summary>
        Many = 4,
    }

    /// <summary>Gets the picture sizes.</summary>
    private static Gen<int> Picture => Gen.Int[0, LargestPicture];

    /// <summary>Gets the box sides.</summary>
    private static Gen<int> Side => Gen.Int[SmallestSide, LargestSide];

    /// <summary>Every appearance signs and the signature checks out.</summary>
    [Test]
    public void EveryAppearanceSigns() =>
        Gen.Select(Gen.Select(Side, Side, Picture), Gen.Enum<Text>(), Gen.Bool, Gen.Bool).Sample(
            static (box, text, sized, described) =>
            {
                var appearance = new PdfSignatureAppearance
                {
                    Rectangle = new(Corner, Corner, Corner + box.Item1, Corner + box.Item2),
                    Lines = LinesFor(text),
                    ShowName = text != Text.None,
                    ShowReason = text != Text.None,
                    ShowLocation = text != Text.None,
                    ShowDate = text != Text.None,
                    Image = box.Item3 == 0 ? null : new PdfWatermarkBitmap(new byte[box.Item3 * box.Item3 * BytesPerPixel], box.Item3, box.Item3, box.Item3),
                    FontSize = sized ? SmallestSide : 0,
                    Description = described ? "A signature" : null,
                };
                var options = new PdfSigningOptions { Appearance = appearance, Reason = "Review", Location = "Here" };
                var signed = SigningFixtures.Sign(SignatureFixtures.Blank(), SignatureFixtures.Signer, options);
                return SigningFixtures.Validate(signed, SignatureFixtures.Signer)[0].SignatureValid;
            },
            iter: Samples);

    /// <summary>Text is drawn for given lines, or for any detail shown when no lines are given.</summary>
    [Test]
    public void TextNeedsALineOrAShownDetail() =>
        Gen.Select(Gen.Bool.Array[1 + 1 + 1 + 1], Gen.String.Array[0, 1 + 1], Gen.Bool).Sample(
            static (flags, given, useGiven) =>
            {
                var lines = useGiven ? given : null;
                var appearance = new PdfSignatureAppearance { Lines = lines, ShowName = flags[0], ShowReason = flags[1], ShowLocation = flags[1 + 1], ShowDate = flags[1 + 1 + 1] };
                return appearance.HasText == (lines is null ? flags.Contains(true) : lines.Length > 0);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Only a simple font of the document can draw the text.</summary>
    [Test]
    public void OnlySimpleDocumentFontsDraw()
    {
        var file = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /Font /Subtype /Type0 /BaseFont /Composite /Encoding /Identity-H >>");
        Gen.OneOf(Gen.Const(SimpleFont), Gen.Const(CompositeFont), Gen.Const(MissingFont)).Sample(
            number =>
            {
                var appearance = new PdfSignatureAppearance { Rectangle = new(Corner, Corner, LargestSide, LargestSide), DocumentFont = new(number, 0) };
                var options = new PdfSigningOptions { Appearance = appearance };
                try
                {
                    var signed = SigningFixtures.Sign(file, SignatureFixtures.Signer, options);
                    return number == SimpleFont && SigningFixtures.Validate(signed, SignatureFixtures.Signer)[0].SignatureValid;
                }
                catch (ArgumentException)
                {
                    return number != SimpleFont;
                }
            },
            iter: Samples);
    }

    /// <summary>Gets the caller's lines for one kind of text.</summary>
    /// <param name="text">The kind.</param>
    /// <returns>The lines, or <see langword="null"/> for the automatic ones.</returns>
    private static IReadOnlyList<string>? LinesFor(Text text) =>
        text switch
        {
            Text.Short => ["Approved"],
            Text.Long => [new('W', LongLine)],
            Text.Many => [.. Enumerable.Repeat("line", LongLine)],
            Text.None => [],
            _ => null,
        };
}
