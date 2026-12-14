// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Interchange;

/// <summary>The element and attribute names of XFDF (ISO 19444-1).</summary>
internal static class XfdfNames
{
    /// <summary>The XFDF namespace.</summary>
    internal const string Namespace = "http://ns.adobe.com/xfdf/";

    /// <summary>The root element.</summary>
    internal const string Root = "xfdf";

    /// <summary>The element naming the PDF file.</summary>
    internal const string File = "f";

    /// <summary>The element holding the file identifiers.</summary>
    internal const string Ids = "ids";

    /// <summary>The element holding the form fields.</summary>
    internal const string Fields = "fields";

    /// <summary>The element of one form field.</summary>
    internal const string Field = "field";

    /// <summary>The element holding the annotations.</summary>
    internal const string Annots = "annots";

    /// <summary>The element of a field value.</summary>
    internal const string Value = "value";

    /// <summary>The element of a rich text field value.</summary>
    internal const string ValueRichText = "value-richtext";

    /// <summary>The element of an annotation's text.</summary>
    internal const string Contents = "contents";

    /// <summary>The element of an annotation's rich text.</summary>
    internal const string ContentsRichText = "contents-richtext";

    /// <summary>The element of a default appearance string.</summary>
    internal const string DefaultAppearance = "defaultappearance";

    /// <summary>The element of a default style string.</summary>
    internal const string DefaultStyle = "defaultstyle";

    /// <summary>The element of a pop-up window.</summary>
    internal const string Popup = "popup";

    /// <summary>The element holding the strokes of an ink annotation.</summary>
    internal const string InkList = "inklist";

    /// <summary>The element of one stroke.</summary>
    internal const string Gesture = "gesture";

    /// <summary>The element holding the points of a polygon or polyline.</summary>
    internal const string Vertices = "vertices";

    /// <summary>The element holding an attached file's bytes.</summary>
    internal const string Data = "data";

    /// <summary>The XHTML namespace rich text uses.</summary>
    internal const string Xhtml = "http://www.w3.org/1999/xhtml";

    /// <summary>The exact PDF names and the XFDF elements that represent them.</summary>
    private static readonly Dictionary<string, string> Elements = new(StringComparer.Ordinal)
    {
        ["Text"] = "text",
        ["Highlight"] = "highlight",
        ["Underline"] = "underline",
        ["StrikeOut"] = "strikeout",
        ["Squiggly"] = "squiggly",
        ["Ink"] = "ink",
        ["Square"] = "square",
        ["Circle"] = "circle",
        ["Line"] = "line",
        ["Polygon"] = "polygon",
        ["PolyLine"] = "polyline",
        ["FreeText"] = "freetext",
        ["Stamp"] = "stamp",
        ["Caret"] = "caret",
        ["FileAttachment"] = "fileattachment",
    };

    /// <summary>The reverse lookup is case insensitive for XML input, unlike the PDF lookup.</summary>
    private static readonly Dictionary<string, string> Subtypes = CreateSubtypes();

    /// <summary>Finds the PDF subtype an annotation element stands for.</summary>
    /// <param name="element">The element's local name.</param>
    /// <param name="subtype">The PDF subtype.</param>
    /// <returns><see langword="true"/> when the element is an annotation this library carries.</returns>
    internal static bool TryGetSubtype(string? element, out string subtype)
    {
        subtype = Subtypes.GetValueOrDefault(element ?? string.Empty, string.Empty);
        return subtype.Length > 0;
    }

    /// <summary>Finds the element for a PDF subtype.</summary>
    /// <param name="subtype">The PDF subtype.</param>
    /// <param name="element">The element's name.</param>
    /// <returns><see langword="true"/> when the subtype has an element.</returns>
    internal static bool TryGetElement(string? subtype, out string element)
    {
        element = Elements.GetValueOrDefault(subtype ?? string.Empty, string.Empty);
        return element.Length > 0;
    }

    /// <summary>Indexes each supported element under its XML spelling.</summary>
    /// <returns>The case-insensitive element-to-subtype mapping.</returns>
    private static Dictionary<string, string> CreateSubtypes()
    {
        var result = new Dictionary<string, string>(Elements.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var mapping in Elements)
        {
            result.Add(mapping.Value, mapping.Key);
        }

        return result;
    }
}
