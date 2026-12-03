// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;

namespace HyperPdfLibrary.Composition;

/// <summary>Reads presentation MathML into math nodes, refusing document types and external entities.</summary>
internal static class MathMLReader
{
    /// <summary>The most characters a formula's MathML may have, a guard against huge input.</summary>
    private const long MaximumCharacters = 1_000_000;

    /// <summary>The deepest elements may be nested, a guard against stack exhaustion.</summary>
    private const int MaximumDepth = 64;

    /// <summary>The place of the third child, the superscript of an <c>msubsup</c>.</summary>
    private const int ThirdChild = 2;

    /// <summary>Turns layout elements into nodes, by element name; any other element is a row of its children.</summary>
    private static readonly Dictionary<string, LayoutConverter> LayoutConverters = new(StringComparer.Ordinal)
    {
        ["mfrac"] = static (_, children, depth) => new PdfMathFraction(Child(children, 0, depth), Child(children, 1, depth)),
        ["msup"] = static (_, children, depth) => new PdfMathScripts(Child(children, 0, depth)) { Superscript = Child(children, 1, depth) },
        ["msub"] = static (_, children, depth) => new PdfMathScripts(Child(children, 0, depth)) { Subscript = Child(children, 1, depth) },
        ["msubsup"] = static (_, children, depth) =>
            new PdfMathScripts(Child(children, 0, depth)) { Subscript = Child(children, 1, depth), Superscript = Child(children, ThirdChild, depth) },
        ["msqrt"] = static (_, children, depth) => new PdfMathRoot(Row(children, depth)),
        ["mroot"] = static (_, children, depth) => new PdfMathRoot(Child(children, 0, depth)) { Index = Child(children, 1, depth) },
        ["mfenced"] = static (element, children, depth) =>
            new PdfMathFenced(Row(children, depth)) { Open = (string?)element.Attribute("open") ?? "(", Close = (string?)element.Attribute("close") ?? ")" },
        ["semantics"] = static (_, children, depth) => children.Count > 0 ? Convert(children[0], depth + 1) : new PdfMathRow([]),
        ["annotation"] = Nothing,
        ["annotation-xml"] = Nothing,
        ["none"] = Nothing,
        ["mprescripts"] = Nothing,
    };

    /// <summary>Turns a layout element into a node.</summary>
    /// <param name="element">The element.</param>
    /// <param name="children">Its child elements.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The node.</returns>
    private delegate PdfMathNode LayoutConverter(XElement element, List<XElement> children, int depth);

    /// <summary>Reads MathML.</summary>
    /// <param name="mathML">The MathML.</param>
    /// <param name="alternative">The <c>alttext</c> of the root, or <see langword="null"/>.</param>
    /// <returns>The formula.</returns>
    /// <exception cref="FormatException">The text is not well formed MathML.</exception>
    internal static PdfMathNode Read(string mathML, out string? alternative)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumCharacters,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };
        XElement root;
        try
        {
            using var text = new StringReader(mathML);
            using var reader = XmlReader.Create(text, settings);
            root = XElement.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new FormatException($"The MathML is not well formed: {exception.Message}", exception);
        }

        alternative = (string?)root.Attribute("alttext");
        return Convert(root, 0);
    }

    /// <summary>Turns an element into a node.</summary>
    /// <param name="element">The element.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The node.</returns>
    /// <exception cref="FormatException">The MathML is nested too deeply or an element is missing a child it needs.</exception>
    private static PdfMathNode Convert(XElement element, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new FormatException("The MathML is nested too deeply.");
        }

        var children = new List<XElement>();
        foreach (var child in element.Elements())
        {
            children.Add(child);
        }

        return ConvertText(element) ?? ConvertLayout(element, children, depth);
    }

    /// <summary>Turns a token element into text.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The node, or <see langword="null"/> when the element is not a token.</returns>
    private static PdfMathText? ConvertText(XElement element) => element.Name.LocalName switch
    {
        "mi" => PdfMathText.Identifier(element.Value.Trim()),
        "mn" => PdfMathText.Number(element.Value.Trim()),
        "mo" => PdfMathText.Operator(element.Value.Trim()),
        "mtext" or "ms" => new(element.Value, PdfMathTextKind.Text),
        "mspace" => new(" ", PdfMathTextKind.Text),
        _ => null,
    };

    /// <summary>Turns a layout element into a node.</summary>
    /// <param name="element">The element.</param>
    /// <param name="children">Its child elements.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The node.</returns>
    /// <exception cref="FormatException">An element is missing a child it needs.</exception>
    private static PdfMathNode ConvertLayout(XElement element, List<XElement> children, int depth) =>
        LayoutConverters.TryGetValue(element.Name.LocalName, out var convert) ? convert(element, children, depth) : Row(children, depth);

    /// <summary>Turns an element that shows nothing, such as an annotation, into an empty row.</summary>
    /// <param name="element">The element.</param>
    /// <param name="children">Its child elements.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>An empty row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PdfMathRow Nothing(XElement element, List<XElement> children, int depth) => new([]);

    /// <summary>Turns elements into one node: the node itself when there is one, or a row.</summary>
    /// <param name="children">The elements.</param>
    /// <param name="depth">How deep their parent is.</param>
    /// <returns>The node.</returns>
    private static PdfMathNode Row(List<XElement> children, int depth)
    {
        if (children.Count == 1)
        {
            return Convert(children[0], depth + 1);
        }

        var items = new List<PdfMathNode>(children.Count);
        foreach (var child in children)
        {
            items.Add(Convert(child, depth + 1));
        }

        return new PdfMathRow(items);
    }

    /// <summary>Gets a child an element needs.</summary>
    /// <param name="children">The element's children.</param>
    /// <param name="index">The child's place.</param>
    /// <param name="depth">How deep the element is.</param>
    /// <returns>The child's node.</returns>
    /// <exception cref="FormatException">The child is missing.</exception>
    private static PdfMathNode Child(List<XElement> children, int index, int depth) =>
        index < children.Count ? Convert(children[index], depth + 1) : throw new FormatException($"A MathML element needs at least {index + 1} children.");
}
