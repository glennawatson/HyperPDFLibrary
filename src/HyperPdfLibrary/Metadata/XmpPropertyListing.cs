// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Metadata;

/// <summary>Lists the properties of an XMP packet for display, with the usual schema prefixes in place of namespace addresses.</summary>
public static class XmpPropertyListing
{
    /// <summary>Separates the items of an array property in a listed value.</summary>
    private const string ItemSeparator = "; ";

    /// <summary>The schema prefixes shown instead of namespace addresses.</summary>
    private static readonly KeyValuePair<string, string>[] Prefixes =
    [
        new(XmpMetadata.DublinCoreNamespace, "dc"),
        new(XmpMetadata.XmpNamespace, "xmp"),
        new(XmpMetadata.PdfNamespace, "pdf"),
        new(XmpMetadata.PdfAIdNamespace, "pdfaid"),
        new(XmpMetadata.PdfUaIdNamespace, "pdfuaid"),
        new(XmpMetadata.XmpMediaManagementNamespace, "xmpMM"),
        new(XmpMetadata.XmpRightsNamespace, "xmpRights"),
        new(XmpMetadata.PdfXNamespace, "pdfx"),
        new(XmpMetadata.PdfDeclarationsNamespace, "pdfd"),
        new(XmpMetadata.PdfAExtensionNamespace, "pdfaExtension"),
        new(XmpMetadata.PdfASchemaNamespace, "pdfaSchema"),
        new(XmpMetadata.PdfAPropertyNamespace, "pdfaProperty"),
    ];

    /// <summary>Lists every property of a packet, sorted by name.</summary>
    /// <param name="xmp">The packet.</param>
    /// <returns>The properties, each with a prefixed name and its values on one line.</returns>
    public static XmpListedProperty[] List(XmpMetadata xmp)
    {
        ArgumentNullException.ThrowIfNull(xmp);
        var result = new XmpListedProperty[xmp.Properties.Count];
        var index = 0;
        foreach (var (key, values) in xmp.Properties)
        {
            result[index] = new(DisplayName(key), string.Join(ItemSeparator, values));
            index++;
        }

        Array.Sort(result, static (first, second) => string.CompareOrdinal(first.Name, second.Name));
        return result;
    }

    /// <summary>Turns a property key into a short name, such as <c>dc:title</c>, when its namespace is a known schema.</summary>
    /// <param name="key">The property key, <c>{namespace-uri}local-name</c>.</param>
    /// <returns>The prefixed name, or the key unchanged when the namespace is unknown or the key has none.</returns>
    public static string DisplayName(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var close = key.IndexOf('}', StringComparison.Ordinal);
        if (key.Length < 2 || key[0] != '{' || close < 0)
        {
            return key;
        }

        var address = key.AsSpan(1, close - 1);
        foreach (var (known, prefix) in Prefixes)
        {
            if (address.SequenceEqual(known))
            {
                return $"{prefix}:{key.AsSpan(close + 1)}";
            }
        }

        return key;
    }
}
