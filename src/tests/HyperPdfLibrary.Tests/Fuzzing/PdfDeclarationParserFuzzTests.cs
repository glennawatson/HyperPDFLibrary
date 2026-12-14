// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks RDF attribute, nested description and scalar forms of PDF declarations.</summary>
public sealed class PdfDeclarationParserFuzzTests
{
    /// <summary>The number of generated packets.</summary>
    private const int Samples = 32;

    /// <summary>Nested descriptions may supply or inherit the profile and preserve direct claim text and foreign properties.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    [Test]
    public void AlternateRdfForms(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Bool).Sample(
            (letter, replace) =>
            {
                var profile = $"urn:{letter}";
                var attribute = replace ? $"d:conformsTo=\"{profile}\"" : string.Empty;
                var expected = replace ? profile : "urn:outer";
                var packet = Encoding.UTF8.GetBytes($"""
                    <r:RDF xmlns:r="{XmpMetadataFuzzTests.Rdf}" xmlns:d="{XmpMetadata.PdfDeclarationsNamespace}" xmlns:o="urn:other">
                    <r:Description><d:declarations/><d:declarations><r:Bag><r:li/><r:li d:conformsTo="urn:outer">
                    <r:Description {attribute}>
                    <o:foreign>out</o:foreign><d:future>retained</d:future><d:claimData><r:Bag><r:li>
                    <r:Description d:claimDate="2025"><o:foreign>in</o:foreign><d:future>new</d:future>
                    <d:claimReport r:resource="urn:report"/><d:claimBy/><d:claimCredentials xml:space="preserve">
                    <![CDATA[{letter}]]><o:nested>ignored</o:nested>!
                    </d:claimCredentials></r:Description></r:li></r:Bag></d:claimData>
                    </r:Description></r:li></r:Bag></d:declarations></r:Description></r:RDF>
                    """);
                var metadata = XmpParser.Parse(packet, cancellationToken);
                var declaration = metadata.Declarations[^1];
                var claim = declaration.ClaimData.Single();
                return metadata.Declarations[0].ConformsTo is null && declaration.ConformsTo == expected && claim.ClaimBy is { Length: 0 } && claim.ClaimDate == "2025"
                    && claim.ClaimReport == "urn:report" && claim.ClaimCredentials?.Trim() == $"{letter}!"
                    && metadata.GetValues("urn:other", "foreign").SequenceEqual(["out", "in"]);
            },
            iter: Samples);
}
