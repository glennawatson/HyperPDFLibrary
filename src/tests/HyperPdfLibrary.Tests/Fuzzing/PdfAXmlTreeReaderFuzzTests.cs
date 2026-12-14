// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the XML node boundaries that matter when reading RDF values.</summary>
public sealed class PdfAXmlTreeReaderFuzzTests
{
    /// <summary>Comments do not interrupt text; a CDATA section does. Preserved whitespace is a text node.</summary>
    [Test]
    public void TextOnEitherSideOfACommentIsJoined() =>
        Gen.OneOf("x", " ", "abc").Sample(static value =>
        {
            var tree = PdfAXmlTreeReader.Read($"<?xml version='1.0'?><root xml:space='preserve'>{value}<!-- ignored -->b<![CDATA[c]]> </root>");
            return tree.Children[0].Children is [{ Kind: PdfAXmlNodeKind.Text } text, { Kind: PdfAXmlNodeKind.CData, Value: "c" }, { Kind: PdfAXmlNodeKind.Text, Value: " " }]
                && text.Value == $"{value}b";
        });
}
