// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Describes a property in packets of every shape.</summary>
public sealed class XmpExtensionSchemasFuzzTests
{
    /// <summary>The number of generated packets.</summary>
    private const int Samples = 20_000;

    /// <summary>The namespace of the property added.</summary>
    private const string Namespace = "https://example.com/ns/test/1.0/";

    /// <summary>The namespace declaration of RDF.</summary>
    private const string Rdf = " xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"";

    /// <summary>The bodies an RDF element may hold.</summary>
    private static readonly string[] Bodies =
    [
        string.Empty,
        "<rdf:Description/>",
        "<rdf:Description rdf:about=\"uuid:1\"/>",
        "<Description/>",
        "<rdf:Description><pdfaExtension:schemas xmlns:pdfaExtension=\"e\"><rdf:Bag></rdf:Bag></pdfaExtension:schemas></rdf:Description>",
        "<rdf:Description><pdfaExtension:schemas xmlns:pdfaExtension=\"e\"><rdf:Bag/></pdfaExtension:schemas></rdf:Description>",
        "<rdf:Description><pdfaExtension:schemas xmlns:pdfaExtension=\"e\"/></rdf:Description>",
        $"<rdf:Description xmlns:pdfaSchema=\"s\" pdfaSchema:namespaceURI=\"{Namespace}\"/>",
        "<rdf:Description>",
        "<!-- <pdfaExtension:schemas><rdf:Bag> -->",
        $"<rdf:Description xmlns:pdfaSchema=\"s\"><pdfaSchema:namespaceURI>{Namespace}</pdfaSchema:namespaceURI></rdf:Description>",
    ];

    /// <summary>The result is nothing or a well formed packet that describes the namespace.</summary>
    [Test]
    public void DescribedPacketsAreWellFormed() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Int[0, Bodies.Length - 1],
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (body, declared, open, wide, dashes) =>
            {
                var declaration = declared ? Rdf : string.Empty;
                var rdf = open ? $"<rdf:RDF{declaration}>{Bodies[body]}</rdf:RDF>" : $"<rdf:RDF{declaration}/>";
                var text = $"<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">{(declared || open ? rdf : string.Empty)}</x:xmpmeta>";
                var packet = wide ? Encoding.BigEndianUnicode.GetBytes(text) : Encoding.UTF8.GetBytes(text);
                var result = XmpExtensionSchemas.Describe(packet, new("Test schema", Namespace, "test", "Flag", "Boolean", dashes ? "A -- flag." : "A test flag."));
                return result is null || XmpEditor.IsWellFormed(result) || ReferenceEquals(result, packet);
            },
            iter: Samples);
}
