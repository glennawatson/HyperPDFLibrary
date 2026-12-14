// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that repairing a control character preserves surrounding Unicode in each supported XMP encoding.</summary>
public sealed class PdfAXmpPacketRepairFuzzTests
{
    /// <summary>The first Unicode code point outside the basic multilingual plane.</summary>
    private const int SupplementaryStart = 0x10000;

    /// <summary>The largest ASCII control represented by five decimal digits after adding SupplementaryStart.</summary>
    private const int LastLowControl = 0x1F;

    /// <summary>The toolkit's second read consumes UTF-16 and UTF-32 marks but treats the UTF-8 mark as text before the root.</summary>
    /// <param name="encodingName">The XML encoding.</param>
    /// <param name="includeMark">Whether the bytes start with the encoding's preamble.</param>
    [Test]
    [Arguments("utf-8", true)]
    [Arguments("utf-8", false)]
    [Arguments("utf-16", true)]
    [Arguments("utf-16", false)]
    [Arguments("utf-16BE", true)]
    [Arguments("utf-16BE", false)]
    [Arguments("utf-32", true)]
    [Arguments("utf-32", false)]
    [Arguments("utf-32BE", true)]
    [Arguments("utf-32BE", false)]
    public void ByteOrderMarksFollowTheToolkitDecoder(string encodingName, bool includeMark) =>
        Gen.Byte.Sample(value =>
        {
            var encoding = Encoding.GetEncoding(encodingName);
            var words = string.Create(CultureInfo.InvariantCulture, $"Book {value} 漢字");
            const string schema = "http://purl.org/dc/elements/1.1/";
            const string rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
            var xml = $"<rdf:RDF xmlns:rdf=\"{rdf}\"><rdf:Description rdf:about=\"\" xmlns:dc=\"{schema}\"><dc:format>{words}\u0001end</dc:format></rdf:Description></rdf:RDF>";
            var body = encoding.GetBytes(xml);
            var packet = includeMark ? [.. encoding.GetPreamble(), .. body] : body;
            var read = PdfAXmpPacketReader.Read(packet);
            return includeMark && encodingName == "utf-8"
                ? !read.IsWellFormed
                : read.IsWellFormed && read.TryGetSimple(schema, "format", out var format) && format == $"{words} end";
        });

    /// <summary>The toolkit treats a five-digit decimal reference as a control if its low UTF-16 code unit is a control.</summary>
    [Test]
    public void DecimalControlReferencesFollowTheToolkit() =>
        Gen.Int[0, LastLowControl].Sample(static low =>
        {
            var reference = string.Create(CultureInfo.InvariantCulture, $"&#{SupplementaryStart + low};");
            var input = $"&#1;{reference}&#x7F;";
            var expected = low is '\t' or '\n' or '\r' ? $" {reference} " : "   ";
            return PdfAXmpPacketRepair.ReplaceControls(input) == expected;
        });

    /// <summary>Incomplete and overlong control references remain text so the XML reader can decide whether the packet is well formed.</summary>
    [Test]
    public void IncompleteReferencesAreNotConsumed() =>
        Gen.Byte.Sample(static value =>
        {
            var suffix = value.ToString(CultureInfo.InvariantCulture);
            var text = $"&amp; &#; &#xg; &#000000{suffix}; &#x00000{suffix}; &#1";
            var truncated = $"{suffix}&#";
            return PdfAXmpPacketRepair.ReplaceControls(text) == text
                && PdfAXmpPacketRepair.ReplaceControls(truncated) == truncated
                && PdfAXmpPacketRepair.GuessEncoding([]) == PdfAXmpPacketRepair.Utf8
                && PdfAXmpPacketRepair.GuessEncoding([value]) == PdfAXmpPacketRepair.Utf8;
        });
}
