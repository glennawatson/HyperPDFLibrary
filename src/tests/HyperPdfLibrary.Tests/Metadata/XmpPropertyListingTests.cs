// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Metadata;

/// <summary>Checks that the properties of an XMP packet are listed for display with the usual schema prefixes.</summary>
public sealed class XmpPropertyListingTests
{
    /// <summary>The number of properties in the packet.</summary>
    private const int PropertyCount = 4;

    /// <summary>The names the packet's properties are listed under, in order.</summary>
    private static readonly string[] SortedNames = ["dc:creator", "dc:title", "pdfaid:part", "{http://example.test/own/}colour"];

    /// <summary>Gets a packet with a title, two creators, a PDF/A part and a property in a schema the listing does not know.</summary>
    private static ReadOnlySpan<byte> Packet =>
        "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"u8
        + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:own=\"http://example.test/own/\">"u8
        + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title>"u8
        + "<dc:creator><rdf:Seq><rdf:li>Ada</rdf:li><rdf:li>Grace</rdf:li></rdf:Seq></dc:creator>"u8
        + "<pdfaid:part>2</pdfaid:part><own:colour>blue</own:colour>"u8
        + "</rdf:Description></rdf:RDF></x:xmpmeta>"u8;

    /// <summary>Known schemas get their prefix, array items share a line, and the list is sorted by name.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ListsThePropertiesSortedWithPrefixes()
    {
        var xmp = XmpParser.Parse(Packet.ToArray(), CancellationToken.None);

        var listed = XmpPropertyListing.List(xmp);

        await Assert.That(listed.Length).IsEqualTo(PropertyCount);
        await Assert.That(listed.Select(static property => property.Name).ToArray()).IsEquivalentTo(SortedNames);
        await Assert.That(listed[0]).IsEqualTo(new("dc:creator", "Ada; Grace"));
        await Assert.That(listed[1]).IsEqualTo(new("dc:title", "Report"));
    }

    /// <summary>A packet with no properties lists nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task AnEmptyPacketListsNothing() =>
        await Assert.That(XmpPropertyListing.List(XmpMetadata.Empty)).IsEmpty();

    /// <summary>A key with an unknown namespace, no namespace or a broken brace is returned unchanged.</summary>
    /// <param name="key">The property key.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("{http://example.test/own/}colour")]
    [Arguments("plain")]
    [Arguments("{unclosed")]
    [Arguments("{")]
    [Arguments("")]
    public async Task UnknownKeysAreReturnedUnchanged(string key) =>
        await Assert.That(XmpPropertyListing.DisplayName(key)).IsEqualTo(key);

    /// <summary>A key in a known namespace is shortened to its prefix and local name.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task KnownNamespacesGetTheirPrefix() =>
        await Assert.That(XmpPropertyListing.DisplayName(XmpMetadata.Key(XmpMetadata.XmpNamespace, "CreatorTool"))).IsEqualTo("xmp:CreatorTool");

    /// <summary>A missing packet or key is refused up front.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NullsAreRefused()
    {
        await Assert.That(static () => XmpPropertyListing.List(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => XmpPropertyListing.DisplayName(null!)).Throws<ArgumentNullException>();
    }
}
