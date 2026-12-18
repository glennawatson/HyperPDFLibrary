// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>Measures listing the properties of an XMP packet for display.</summary>
public class XmpPropertyListingBenchmarks
{
    /// <summary>A key in a known schema.</summary>
    private const string KnownKey = "{http://purl.org/dc/elements/1.1/}title";

    /// <summary>A key in a schema the listing does not know.</summary>
    private const string UnknownKey = "{http://example.test/own/}colour";

    /// <summary>The packet to list.</summary>
    private XmpMetadata? _xmp;

    /// <summary>Gets a packet with a title, two creators, a PDF/A part and a property in an unknown schema.</summary>
    private static ReadOnlySpan<byte> Packet =>
        "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"u8
        + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:own=\"http://example.test/own/\">"u8
        + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title>"u8
        + "<dc:creator><rdf:Seq><rdf:li>Ada</rdf:li><rdf:li>Grace</rdf:li></rdf:Seq></dc:creator>"u8
        + "<pdfaid:part>2</pdfaid:part><own:colour>blue</own:colour>"u8
        + "</rdf:Description></rdf:RDF></x:xmpmeta>"u8;

    /// <summary>Reads the packet once.</summary>
    [GlobalSetup]
    public void Setup() => _xmp = XmpParser.Parse(Packet.ToArray(), CancellationToken.None);

    /// <summary>Lists every property of the packet.</summary>
    /// <returns>The number of properties.</returns>
    [Benchmark(Baseline = true)]
    public int ListProperties() => XmpPropertyListing.List(_xmp!).Length;

    /// <summary>Shortens a key in a known schema.</summary>
    /// <returns>The length of the short name.</returns>
    [Benchmark]
    public int NameAKnownKey() => XmpPropertyListing.DisplayName(KnownKey).Length;

    /// <summary>Looks a key in an unknown schema up through every known prefix.</summary>
    /// <returns>The length of the name.</returns>
    [Benchmark]
    public int NameAnUnknownKey() => XmpPropertyListing.DisplayName(UnknownKey).Length;
}
