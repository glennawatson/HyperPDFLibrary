// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks XMP simple, container and structured value types independently of XML serialization.</summary>
public sealed class PdfAXmpTypeChecksFuzzTests
{
    /// <summary>The name of the simple text type.</summary>
    private const string TextType = "text";

    /// <summary>Dates, integers and XPath expressions only match simple values; unknown types do not match any form.</summary>
    [Test]
    public void SimpleTypesRespectFormAndSyntax() =>
        Gen.Int.Sample(static id =>
        {
            var types = new PdfAXmpTypeSet();
            const string integerType = "integer";
            const string xpathType = "xpath";
            types.Types.Add(integerType, PdfAXmpType.Matching(PdfAXmpPatterns.Integer()));
            types.Types.Add("date", new(PdfAXmpTypeKind.Date, null, null, null, null));
            types.Types.Add(xpathType, new(PdfAXmpTypeKind.XPath, null, null, null, null));
            var node = new PdfAXmpNode(null, "value", null, id.ToString(CultureInfo.InvariantCulture));
            if (!PdfAXmpTypeChecks.Matches(node, integerType, types) || !PdfAXmpTypeChecks.Matches(node, xpathType, types))
            {
                return false;
            }

            node.Value = "//*[";
            if (PdfAXmpTypeChecks.Matches(node, xpathType, types) || PdfAXmpTypeChecks.Matches(node, integerType, types))
            {
                return false;
            }

            node.Value = "2000-01-01";
            var isDate = PdfAXmpTypeChecks.Matches(node, "date", types);
            node.Form = PdfAXmpForm.Struct;
            return isDate && !PdfAXmpTypeChecks.Matches(node, "date", types) && !PdfAXmpTypeChecks.Matches(node, xpathType, types)
                && !PdfAXmpTypeChecks.Matches(node, integerType, types) && !PdfAXmpTypeChecks.Matches(node, "unknown", types)
                && PdfAXmpTypeChecks.Matches(node, "any", types);
        });

    /// <summary>An array needs the requested order and correctly typed items; a bare container type defaults to text.</summary>
    [Test]
    public void ArrayKindsAndItemTypesAreIndependent() =>
        Gen.Select(Gen.String, Gen.OneOf("Bag", "Alt", "Seq"), Gen.OneOf(PdfAXmpForm.Array, PdfAXmpForm.Ordered, PdfAXmpForm.Alternate, PdfAXmpForm.Struct)).Sample(
            static (value, kind, flag) =>
            {
                var types = new PdfAXmpTypeSet();
                types.Types.Add(TextType, PdfAXmpType.AnyText);
                types.Types.Add("lang alt", new(PdfAXmpTypeKind.LanguageAlternative, null, null, null, null));
                var node = new PdfAXmpNode(null, "list", null, string.Empty) { Form = flag };
                node.Children.Add(new(null, PdfAXmpNode.ItemName, null, value));
                var expected = kind switch
                {
                    "Bag" => flag == PdfAXmpForm.Array,
                    "Alt" => flag == PdfAXmpForm.Alternate,
                    _ => flag == PdfAXmpForm.Ordered,
                };
                var matches = PdfAXmpTypeChecks.Matches(node, $"\t{kind} ", types);
                node.Children[0].Form = PdfAXmpForm.Struct;
                var badItem = PdfAXmpTypeChecks.Matches(node, kind, types);
                const string languageAlternative = "Lang Alt";
                var populated = PdfAXmpTypeChecks.Matches(node, languageAlternative, types);
                node.Children.Clear();
                var empty = PdfAXmpTypeChecks.Matches(node, languageAlternative, types);
                node.Form |= PdfAXmpForm.AltText;
                return matches == expected && !badItem && !populated && empty == (flag == PdfAXmpForm.Alternate)
                    && PdfAXmpTypeChecks.Matches(node, languageAlternative, types) && PdfAXmpTypeChecks.IsKnown($"bag {kind} text", types)
                    && PdfAXmpTypeChecks.IsKnown(" ", types) && !PdfAXmpTypeChecks.IsKnown("bag unknown", types);
            });

    /// <summary>A structure's fields must use its namespace and its declared value type, not just their local names.</summary>
    [Test]
    public void FieldsUseTheDefinitionsOfTheirHomeSchema() =>
        Gen.Select(Gen.String, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (value, sameName, sameNamespace, simple) =>
        {
            const string uri = "urn:example:record";
            const string recordType = "record";
            var home = new PdfAXmpTypeSet();
            home.Types.Add(TextType, PdfAXmpType.AnyText);
            var fieldType = new PdfAXmpType(PdfAXmpTypeKind.Structure, null, uri, new(StringComparer.Ordinal) { ["label"] = TextType }, home);
            var types = home.Copy();
            types.Types.Add(recordType, fieldType);
            types.Types.Add("nohome", fieldType with { Home = null });
            types.Types.Add("nofields", fieldType with { Fields = null });
            var parent = new PdfAXmpNode(null, recordType, null, string.Empty);
            var simpleParent = PdfAXmpTypeChecks.Matches(parent, recordType, types);
            parent.Form = PdfAXmpForm.Struct;
            var child = new PdfAXmpNode(sameNamespace ? uri : null, sameName ? "label" : "other", null, value);
            if (!simple)
            {
                child.Form = PdfAXmpForm.Array;
            }

            parent.Children.Add(child);
            return !simpleParent && !PdfAXmpTypeChecks.Matches(parent, "nohome", types) && !PdfAXmpTypeChecks.Matches(parent, "nofields", types)
                && PdfAXmpTypeChecks.Matches(parent, recordType, types) == (sameName && sameNamespace && simple);
        });
}
