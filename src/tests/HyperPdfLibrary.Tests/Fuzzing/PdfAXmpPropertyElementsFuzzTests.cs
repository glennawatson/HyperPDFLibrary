// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that equivalent RDF spellings give the same property and conflicting spellings never do.</summary>
public sealed class PdfAXmpPropertyElementsFuzzTests
{
    /// <summary>The namespace shared by the generated properties.</summary>
    private const string Schema = "urn:example:record";

    /// <summary>A scalar can be written as text, a qualified value, an attribute or a structure's value child.</summary>
    [Test]
    public void ScalarSpellingsPreserveTheValue() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var value = Convert.ToHexString(bytes);
            string[] properties =
            [
                $"<p:v>{value}</p:v>",
                $"<p:v rdf:datatype='text' xml:lang='en'>{value}</p:v>",
                $"<p:v rdf:value='{value}' p:unit='cm'/>",
                $"<p:v rdf:resource='{value}'/>",
                $"<p:v rdf:parseType='Resource'><p:unit>cm</p:unit><rdf:value>{value}</rdf:value></p:v>",
                $"<p:v><rdf:Description><rdf:value>{value}</rdf:value></rdf:Description></p:v>",
            ];
            foreach (var property in properties)
            {
                var packet = ReadProperty(property);
                if (!packet.IsWellFormed || !packet.TryGetSimple(Schema, "v", out var actual) || actual != value)
                {
                    return false;
                }
            }

            return ReadRdf($"<rdf:Description p:v='{value}'/>").Property(Schema, "v")?.Value == value;
        });

    /// <summary>Fields of typed nodes, attribute structures and explicit resource structures retain their namespace and value.</summary>
    [Test]
    public void StructureSpellingsPreserveTheirFields() =>
        Gen.Int.Sample(static number =>
        {
            var value = string.Create(CultureInfo.InvariantCulture, $"field{number}");
            string[] structures =
            [
                $"<p:v p:unit='{value}' xml:lang='en'/>",
                $"<p:v rdf:parseType='Resource'><p:unit>{value}</p:unit></p:v>",
                $"<p:v><p:Measurement p:unit='{value}'/></p:v>",
                $"<p:v><p:Description p:unit='{value}'/></p:v>",
            ];
            return Array.TrueForAll(structures, property => ReadProperty(property).Property(Schema, "v") is { IsSimple: false } node && node.Child(Schema, "unit")?.Value == value);
        });

    /// <summary>Array containers preserve duplicate values, item order and the distinctions between bag, sequence and alternative.</summary>
    [Test]
    public void ContainersPreserveTheirKindAndItems() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Int, Gen.Const(shape.Flag()), Gen.Const(shape.Pick("Bag", "Alt", "Seq")))).Sample(static (number, language, container) =>
        {
            var value = string.Create(CultureInfo.InvariantCulture, $"v{number}");
            var item = language ? $"<rdf:li xml:lang='EN_us'>{value}</rdf:li>" : $"<rdf:li>{value}</rdf:li>";
            var packet = ReadProperty($"<p:v> <rdf:{container}>{item}{item}</rdf:{container}> </p:v>");
            var expected = PdfAXmpForm.Array;
            if (container != "Bag")
            {
                expected |= PdfAXmpForm.Ordered;
            }

            if (container == "Alt")
            {
                expected |= PdfAXmpForm.Alternate;
                if (language)
                {
                    expected |= PdfAXmpForm.AltText;
                }
            }

            return packet.Property(Schema, "v") is { Children: [var first, var second] } node && node.Form == expected
                && first.Name == PdfAXmpNode.ItemName && first.Value == value && second.Value == value && first.Language() == (language ? "en-US" : null);
        });

    /// <summary>Invalid content, forbidden names and conflicting qualifiers invalidate the packet, not just the offending property.</summary>
    [Test]
    public void InvalidPropertiesRejectTheDescription() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Int,
            Gen.Const(shape.Pick(
                [
            "<rdf:RDF/>", "<rdf:value/>", "<rdf:li/>", "<v/>", "<p:v/><p:v/>", "<p:v rdf:resource='x'>text</p:v>",
            "<p:v rdf:parseType='Literal'/>", "<p:v rdf:datatype='text'><q/></p:v>", "<p:v rdf:datatype='text' xml:space='default'/>",
            "<p:v><q/></p:v>", "<p:v><rdf:Description/><rdf:Description/></p:v>", "<p:v>text<rdf:Description/></p:v>",
            "<p:v rdf:resource='r' rdf:value='v'/>", "<p:v rdf:nodeID='n' rdf:resource='r'/>", "<p:v rdf:about='a'/>",
            "<p:v rdf:parseType='Resource' xml:lang='en'><rdf:value xml:lang='nl'>v</rdf:value></p:v>",
            "<p:v rdf:parseType='Resource'><rdf:value p:unit='a' rdf:value='v'/><p:unit>b</p:unit></p:v>",
            "<p:v rdf:parseType='Resource'>text</p:v>"])))).Sample(
                static (number, malformed) =>
                    !ReadProperty(string.Create(CultureInfo.InvariantCulture, $"<p:keep>{number}</p:keep>{malformed}")).IsWellFormed,
                iter: FuzzInputs.CombinedCases);

    /// <summary>Descriptions may repeat or omit the shared subject, but cannot name different subjects or identify one twice.</summary>
    [Test]
    public void DescriptionsAgreeOnTheSubject() =>
        Gen.Int.Sample(static number =>
        {
            var subject = string.Create(CultureInfo.InvariantCulture, $"urn:id:{number}");
            var first = $"<rdf:Description rdf:about='{subject}'/>";
            return ReadRdf($"{first}{first}").IsWellFormed && ReadRdf($"{first}<rdf:Description about=''/>").IsWellFormed
                && !ReadRdf($"{first}<rdf:Description rdf:about='different'/>").IsWellFormed
                && !ReadRdf($"<rdf:Description about='{subject}' ID='other'/>").IsWellFormed
                && !ReadRdf($"{first}<rdf:Description rdf:resource='other'/>").IsWellFormed
                && !ReadRdf($"{first}<p:Measurement/>").IsWellFormed && !ReadRdf($"{first}<rdf:li/>").IsWellFormed;
        });

    /// <summary>Reserved RDF terms have different permissions on a description and an empty property.</summary>
    [Test]
    public void EachRdfAttributeIsCheckedInItsOwnContext() =>
        Gen.UInt.Sample(static number =>
        {
            var value = number.ToString(CultureInfo.InvariantCulture);
            const string nodeId = "nodeID";
            const string extra = "extra";
            string[] reserved = ["li", "Description", "about", "ID", nodeId, "RDF", "resource", "parseType", "datatype", "aboutEach", "aboutEachPrefix", "bagID", "value", extra];
            foreach (var term in reserved)
            {
                var expectedDescription = term is "about" or "ID" or nodeId or extra;
                var expectedProperty = term is "ID" or nodeId or "resource" or "value" or extra;
                var description = ReadRdf($"<rdf:Description rdf:{term}='{value}'/>");

                // Four attributes select the empty-element form even for a name that would otherwise select a literal.
                var property = ReadProperty($"<p:v rdf:{term}='{value}' p:a='A' p:b='B' p:c='C'/>");
                if (description.IsWellFormed != expectedDescription || property.IsWellFormed != expectedProperty)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Four ordinary attributes form a structure; the old top-level change log is skipped but nested change logs are not.</summary>
    [Test]
    public void EmptyStructuresAndChangeLogsKeepTheirScope() =>
        Gen.Int.Sample(static number =>
        {
            var value = number.ToString(CultureInfo.InvariantCulture);
            var packet = ReadProperty($"<p:v xmlns:iX='urn:changelog' p:a='{value}' p:b='' p:c='' p:d=''/><iX:changes xmlns:iX='urn:changelog'><broken/></iX:changes>");
            var nested = ReadProperty($"<p:v rdf:parseType='Resource'><iX:changes xmlns:iX='urn:changelog'><rdf:Description p:a='{value}'/></iX:changes></p:v>");
            return packet.Properties is [var node] && node.Child(Schema, "a")?.Value == value && !packet.HasNamespace("urn:changelog")
                && nested.Property(Schema, "v")?.Child("urn:changelog", "changes")?.Child(Schema, "a")?.Value == value;
        });

    /// <summary>A qualified value promotes language ahead of type and preserves both prefixed and default-namespace field names.</summary>
    [Test]
    public void FoldedPropertiesKeepQualifierOrder() =>
        Gen.Bool.Sample(static language =>
        {
            var qualifier = language ? "xml:lang='En_us'" : string.Empty;
            var packet = ReadProperty($"<p:v {qualifier}><p:Type><rdf:value rdf:value='yes' p:unit='m'/><other xmlns='urn:field'>ok</other></p:Type></p:v>");
            var promoted = ReadProperty("<p:v rdf:parseType='Resource'><rdf:value xml:lang='Fr_ca'>oui</rdf:value></p:v>");
            var legacy = ReadProperty($"<title xmlns='{PdfAXmpNames.DublinCoreDeprecated}'>old</title>");
            return packet.Property(Schema, "v") is { Value: "yes" } node && node.Qualifiers[language ? 1 : 0].Name == PdfAXmpNames.TypeQualifier
                && node.Qualifiers[^1] is { Name: "other", Value: "ok" } && promoted.Property(Schema, "v")?.Language() == "fr-CA"
                && legacy.Property(PdfAXmpNames.DublinCore, "title")?.Value == "old";
        });

    /// <summary>A default language item moves first; only its immediate predecessor at index zero inherits its value.</summary>
    [Test]
    public void DefaultLanguageIsPromoted() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(static (number, adjacent) =>
        {
            var value = number.ToString(CultureInfo.InvariantCulture);
            var middle = adjacent ? string.Empty : "<rdf:li>middle</rdf:li>";
            var packet = ReadProperty($"<p:v><rdf:Alt><rdf:li xml:lang='en'>old</rdf:li>{middle}<rdf:li xml:lang='x-default'>{value}</rdf:li></rdf:Alt></p:v>");
            return packet.Property(Schema, "v") is { } node && node.Children[0].Value == value && node.Children[1].Value == (adjacent ? value : "old");
        });

    /// <summary>The maximum RDF nesting is inclusive and depends on the current parser depth.</summary>
    [Test]
    public void ReaderStopsBeyondTheDepthLimit() =>
        Gen.Bool.Sample(static beyond =>
        {
            var tree = new PdfAXmpTree { Depth = beyond ? PdfAXmpTree.MaxDepth : PdfAXmpTree.MaxDepth - 1 };
            var element = new PdfAXmlNode(PdfAXmlNodeKind.Element, new(PdfAXmpNames.Rdf, "rdf", "Description", "rdf:Description"), string.Empty);
            try
            {
                PdfAXmpRdfReader.NodeElement(tree, new(null, string.Empty, null, string.Empty), element, true);
                return !beyond && tree.Depth == PdfAXmpTree.MaxDepth - 1;
            }
            catch (InvalidDataException)
            {
                return beyond;
            }
        });

    /// <summary>Reads the given properties inside a single description.</summary>
    /// <param name="properties">The property elements.</param>
    /// <returns>The parsed packet.</returns>
    private static PdfAXmpPacket ReadProperty(string properties) => ReadRdf($"<rdf:Description>{properties}</rdf:Description>");

    /// <summary>Reads descriptions inside an RDF packet with shared namespaces.</summary>
    /// <param name="descriptions">The node elements.</param>
    /// <returns>The parsed packet.</returns>
    private static PdfAXmpPacket ReadRdf(string descriptions) =>
        PdfAXmpPacketReader.Read(Encoding.UTF8.GetBytes($"<rdf:RDF xmlns:rdf='{PdfAXmpNames.Rdf}' xmlns:p='{Schema}'>{descriptions}</rdf:RDF>"));
}
