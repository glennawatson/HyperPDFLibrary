// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks preservation of a PDF/UA claim in PDF/A metadata.</summary>
public sealed class PdfAConversionXmpFuzzTests
{
    /// <summary>The identification part survives in every edition. PDF/A-1 to PDF/A-3 also describe its schema.</summary>
    [Test]
    public void EarlierEditionsDescribeTheUaIdentificationProperty() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.OneOf(1, PdfAClaim.Part2), Gen.Bool).Sample(static (level, ua, claimed) =>
        {
            var properties = new PdfAConversionProperties(null, [], null, [], null, null, null, null, null, null, claimed ? ua : null);
            var packet = PdfAConversionXmp.Write(properties, level);
            return packet is not null && PdfAXmpPacketReader.Read(packet).IsWellFormed
                && Encoding.UTF8.GetString(packet).Contains("pdfuaid:part", StringComparison.Ordinal) == claimed
                && Encoding.UTF8.GetString(packet).Contains("PDF/UA identification schema", StringComparison.Ordinal) == (claimed && PdfALevels.Part(level) < PdfAClaim.Part4);
        });
}
