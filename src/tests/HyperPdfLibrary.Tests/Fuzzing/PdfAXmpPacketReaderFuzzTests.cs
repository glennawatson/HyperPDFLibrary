// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks where XMP packets find their RDF and which encoding the validator reports.</summary>
public sealed class PdfAXmpPacketReaderFuzzTests
{
    /// <summary>Nested RDF contributes its properties and extension container. A meta wrapper with no RDF stops the search. A typed top-level RDF node is not a description.</summary>
    [Test]
    public void FindTheFirstRdfInTheCorrectWrapper() =>
        Gen.Select(Gen.OneOf("xmpmeta", "xapmeta", "outer"), Gen.OneOf("empty", "invalid", "properties"), Gen.Bool).Sample(static (wrapper, kind, wide) =>
        {
            var body = kind switch
            {
                "empty" => "<child/>",
                "invalid" => "<rdf:RDF><p:typed/></rdf:RDF>",
                _ => "<rdf:RDF><rdf:Description><p:label>yes</p:label><e:schemas><rdf:Bag/></e:schemas></rdf:Description></rdf:RDF>",
            };
            var xml = $"<root xmlns:x='{PdfAXmpNames.Meta}' xmlns:rdf='{PdfAXmpNames.Rdf}' xmlns:p='urn:local' xmlns:e='{PdfAXmpNames.PdfAExtension}'>"
                + $"<?other ignored?><?xpacket begin='x'?><x:{wrapper}><child/>{body}</x:{wrapper}></root>";
            var packet = PdfAXmpPacketReader.Read(wide ? [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(xml)] : Encoding.UTF8.GetBytes(xml));
            return kind switch
            {
                "empty" => packet.IsWellFormed && packet.Header is null && packet.Encoding is null,
                "invalid" => !packet.IsWellFormed,
                _ => packet.IsWellFormed && packet.Encoding == (wide ? "other" : "UTF-8") && packet.Header == "begin='x'"
                    && packet.Properties is [{ Value: "yes" }] && packet.ExtensionSchemas is not null,
            };
        });
}
