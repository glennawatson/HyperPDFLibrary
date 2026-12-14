// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks streaming XMP structures, fragmented text, array ordering and bounded traversal.</summary>
public sealed class XmpParserFuzzTests
{
    /// <summary>The namespace of the generated properties.</summary>
    private const string Property = "urn:test:fields";

    /// <summary>The maximum generated array length, large enough to grow pooled storage.</summary>
    private const int Many = 48;

    /// <summary>Array defaults go first, text fragments join and resource items add only their nested fields.</summary>
    /// <param name="cancellationToken">Cancels the property traversal.</param>
    [Test]
    public void ArrayItemsAndStructures(CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, Many].Sample(
            bytes =>
            {
                var values = Array.ConvertAll(bytes, static b => b.ToString(CultureInfo.InvariantCulture));
                var itemXml = string.Concat(values.Select(static v => $"<r:li>{v}<![CDATA[x]]><ignored>not collected</ignored></r:li>"));
                var packet = Packet($"""
                    <p:emptyStructure r:parseType="Resource"/><p:items><r:Alt>
                    <r:li r:parseType="Resource"><p:value>One</p:value></r:li>
                    <r:li><r:Description p:value="Two"><p:other r:resource="urn:other"/></r:Description></r:li>
                    {itemXml}<r:li/><r:li xml:lang="x-default" xml:space="preserve"> </r:li></r:Alt></p:items>
                    <p:after>Direct<![CDATA[ly]]>!</p:after>
                    """);
                var snapshot = XmpParser.Parse(packet.AsMemory(), cancellationToken);
                return snapshot.IsWellFormed && snapshot.GetValues(Property, "items").SequenceEqual([" ", .. values.Select(static v => $"{v}x"), string.Empty])
                    && snapshot.GetValues(Property, "value").SequenceEqual(["One", "Two"]) && snapshot.GetValue(Property, "other") == "urn:other"
                    && snapshot.GetValue(Property, "after") == "Directly!";
            },
            iter: Many);

    /// <summary>A structure at the nesting limit is skipped without swallowing the next sibling, whether empty or not.</summary>
    /// <param name="cancellationToken">Cancels the property traversal.</param>
    [Test]
    public void SkipDeepStructureOnly(CancellationToken cancellationToken) =>
        Gen.Char['A', 'Z'].Sample(
            letter =>
            {
                var xml = new StringBuilder();
                for (var i = 0; i < PdfLimits.MaxNesting; i++)
                {
                    _ = xml.Append("<p:outer r:parseType=\"Resource\">");
                }

                _ = xml.Append("<p:empty/><p:last>not retained</p:last>");
                for (var i = 0; i < PdfLimits.MaxNesting; i++)
                {
                    _ = xml.Append("</p:outer>");
                }

                _ = xml.Append("<p:sibling>").Append(letter).Append("</p:sibling>");
                var snapshot = XmpParser.Parse(Packet(xml.ToString()), cancellationToken);
                return snapshot.IsWellFormed && snapshot.GetValue(Property, "last") is null && snapshot.GetValue(Property, "sibling") == letter.ToString();
            },
            iter: Many);

    /// <summary>A bad or truncated packet never claims to be well formed, and its raw bytes remain available.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    [Test]
    public void UnfinishedPacketKeepsItsBytes(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.Sample(bytes =>
        {
            byte[] invalid = [.. "<r>"u8, .. Convert.ToHexStringLower(bytes).Select(static c => (byte)c)];
            var metadata = XmpParser.Parse(invalid, cancellationToken);
            return !metadata.IsWellFormed && metadata.RawPacket.AsSpan().SequenceEqual(invalid);
        });

    /// <summary>Fragmented text detaches from pooled working storage; the length guard fires before appending a node.</summary>
    /// <param name="cancellationToken">Cancels appending.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task TextLengthAndOwnership(CancellationToken cancellationToken) =>
        Gen.String.SampleAsync(
            async fragment =>
            {
                XmpTextValue text = default;
                try
                {
                    XmpTextValues.Append(ref text, string.Empty, cancellationToken);
                    XmpTextValues.Append(ref text, fragment, cancellationToken);
                    XmpTextValues.Append(ref text, "!", cancellationToken);
                    XmpTextValues.Append(ref text, fragment, cancellationToken);
                    await Assert.That(XmpTextValues.GetText(text)).IsEqualTo($"{fragment}!{fragment}");
                }
                finally
                {
                    XmpTextValues.Release(ref text);
                }

                var full = new XmpTextValue(null, [], PdfLimits.MaxDecodedLength);
                await Assert.That(() => XmpTextValues.Append(ref full, "!", cancellationToken)).Throws<PdfException>();
            },
            iter: Many);

    /// <summary>Wraps generated fields in a single RDF description.</summary>
    /// <param name="fields">The XML fields.</param>
    /// <returns>The UTF-8 packet.</returns>
    private static byte[] Packet(string fields) => Encoding.UTF8.GetBytes(
        $"""<r:RDF xmlns:r="{XmpMetadataFuzzTests.Rdf}" xmlns:p="{Property}"><r:Description>{fields}</r:Description></r:RDF>""");
}
