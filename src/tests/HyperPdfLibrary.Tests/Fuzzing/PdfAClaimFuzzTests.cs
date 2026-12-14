// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the human-readable PDF/A claim and the parts, levels and format restrictions it represents.</summary>
public sealed class PdfAClaimFuzzTests
{
    /// <summary>Changing the revision does not change any level's label, spelling or recognised part.</summary>
    [Test]
    public void EveryLevelRoundTripsThroughItsIdentification() =>
        Gen.Int.Sample(static revision =>
        {
            foreach (var level in Enum.GetValues<PdfALevel>())
            {
                var part = PdfALevels.Part(level);
                var claim = new PdfAClaim(part, PdfALevels.Conformance(level), revision);
                var label = claim.Label;
                if (!claim.IsRecognised || PdfALevels.FromClaim(claim) != level || PdfALevels.Label(level) != $"PDF/A-{label.ToLowerInvariant()}"
                    || !PdfALevels.Specification(level).StartsWith(string.Create(CultureInfo.InvariantCulture, $"ISO 19005-{part}:"), StringComparison.Ordinal)
                    || claim.ForbidsLzw != (part < PdfAClaim.Part4) || claim.ForbidsTransparency != (part == 1) || claim.ForbidsEmbeddedFiles != (part == 1))
                {
                    return false;
                }
            }

            return PdfALevels.FromClaim(null) is null;
        });

    /// <summary>Only the eleven published part and letter combinations resolve to levels.</summary>
    [Test]
    public void InvalidPartsAndLettersDoNotAcquireALevel() =>
        Gen.Select(Gen.OneOf(-1, 0, 1, PdfAClaim.Part2, PdfAClaim.Part3, PdfAClaim.Part4), Gen.OneOf(null, string.Empty, "A", "B", "U", "E", "F", "b", "AB")).Sample(
            static (part, letter) =>
            {
                var claim = new PdfAClaim(part, letter, null);
                string[] recognised = ["1A", "1B", "2A", "2B", "2U", "3A", "3B", "3U", "4", "4E", "4F"];
                var known = letter is not { Length: 0 } && recognised.Contains(claim.Label, StringComparer.Ordinal);
                return claim.IsRecognised == known && PdfALevels.FromClaim(claim).HasValue == known;
            });

    /// <summary>An accessibility claim alone does not become a PDF/A claim; unknown levels carry no conformance letter.</summary>
    [Test]
    public void NonArchivalMetadataDoesNotSetTheArchivalPart() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (accessibility, value) =>
        {
            var pdf = ConformancePdf.Page();
            var properties = accessibility ? "<ua:part>1</ua:part>" : "<other:n>test</other:n>";
            ConformancePdf.AttachXmp(pdf, "xmlns:ua='http://www.aiim.org/pdfua/ns/id/' xmlns:other='urn:other'", properties);
            using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var invalid = (PdfALevel)(-1 - value);
            var unsupported = new PdfAClaim(-1 - value, null, null);
            return PdfAClaimReading.ClaimsPdfAOrPdfUa(doc.Objects) == accessibility && PdfAClaimReading.ReadPart(doc.Objects) == 0
                && PdfAClaimReading.ReadClaim(doc.Objects) is null && PdfALevels.Conformance(invalid) is null && !unsupported.ForbidsLzw;
        });

    /// <summary>Catalog identification is read without relying on PDF validation or the file's header version.</summary>
    [Test]
    public void PacketPartAndRevisionRemainIndependent() =>
        Gen.Select(Gen.OneOf(1, PdfAClaim.Part2, PdfAClaim.Part3, PdfAClaim.Part4), Gen.OneOf("A", "B", "U", "E", "F"), Gen.UShort).Sample(static (part, letter, year) =>
        {
            var pdf = ConformancePdf.Page();
            ConformancePdf.Claim(pdf, part, letter, year);
            using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var claim = PdfAClaimReading.ReadClaim(document.Objects);
            return claim == new PdfAClaim(part, letter, year) && PdfAClaimReading.ReadPart(document.Objects) == part
                && PdfAClaimReading.ClaimsPdfAOrPdfUa(document.Objects) && PdfAClaimGuard.IsClaimed(document.Objects);
        });
}
