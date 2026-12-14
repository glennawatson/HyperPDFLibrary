// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the actual first and last bytes tested by the PDF/A header rules.</summary>
public sealed class PdfAFileHeaderFuzzTests
{
    /// <summary>The last PDF 1.x version.</summary>
    private const string Pdf17 = "1.7";

    /// <summary>The first PDF 2.x version.</summary>
    private const string Pdf20 = "2.0";

    /// <summary>A file with no header line cannot have a binary header comment. A lone CR after EOF is a complete line ending.</summary>
    [Test]
    public void FilesWithoutAPdfHeaderLackTheBinaryComment() =>
        Gen.OneOf(string.Empty, "unrecognized", "junk\njunk").Sample(static text =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfAFileHeader.CheckHeader(context, Encoding.ASCII.GetBytes(text));
            return context.FailureOf(PdfARule.HeaderBinaryComment) is not null && PdfAFileHeader.DataAfterEnd("%%EOF\r"u8) == 0;
        });

    /// <summary>The 1.7 and 2.0 rules check the complete version at byte zero. The older rule can find a second version on the same header line.</summary>
    [Test]
    public void LeadingBytesAndVersionHaveIndependentEffects() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(string.Empty, "x\r", "0\n")),
            Gen.Const(shape.Pick(Pdf17, Pdf20, "1.8", "x.x", "1", "x%PDF-1.4", "1+4", "1.:", "1./")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(
                static (prefix, version, earlyEnd, binary) =>
                {
                    var header = $"{prefix}%PDF-{version}{(earlyEnd ? "\r" : "\r\n")}";
                    byte[] comment = binary ? [(byte)'%', 0x80, 0xff, 0xfe, 0xfb] : [(byte)'%', 0x80, 0xff, 0xfe, 0x7f];
                    using var doc = StructureDocuments.Open(string.Empty);
                    using var budget = FuzzInputs.Budget();
                    var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                    PdfAFileHeader.CheckHeader(context, [.. Encoding.ASCII.GetBytes(header), .. comment]);
                    var first = prefix.Length == 0;
                    return (context.FailureOf(PdfARule.HeaderPdf17) is null) == (first && version == Pdf17)
                        && (context.FailureOf(PdfARule.HeaderPdf20) is null) == (first && version == Pdf20)
                        && (context.FailureOf(PdfARule.HeaderPdfA1) is null) == (first && version is Pdf17 or "1.8" or Pdf20 or "x%PDF-1.4")
                        && (context.FailureOf(PdfARule.HeaderBinaryComment) is null) == (binary && prefix != "0\n");
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Only one optional line ending follows the final marker. The byte count wraps as a signed byte in the reference reader.</summary>
    [Test]
    public void TrailingDataLengthUsesTheLastMarker() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Pick(string.Empty, "\r", "\n", "\r\n")),
            Gen.Const(shape.Flag()))).Sample(static (length, ending, marked) =>
        {
            var text = (marked ? "%%EOF\n%%EOF" : "%%EO") + ending + new string('x', length);
            var signed = unchecked((sbyte)(ending.Length + length));
            var expected = signed > 0 ? unchecked((sbyte)length) : signed;
            return PdfAFileHeader.DataAfterEnd(Encoding.ASCII.GetBytes(text)) == (marked ? expected : -1);
        });
}
