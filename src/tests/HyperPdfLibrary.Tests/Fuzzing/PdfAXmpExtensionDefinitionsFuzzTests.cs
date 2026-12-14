// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using static HyperPdfLibrary.Conformance.PdfAXmpExtensionDefinitions;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks extension properties and their value types without relying on a predefined schema.</summary>
public sealed class PdfAXmpExtensionDefinitionsFuzzTests
{
    /// <summary>The generated properties' namespace.</summary>
    private const string SchemaUri = "urn:local:schema";

    /// <summary>The extension type used by the generated properties.</summary>
    private const string TypeName = "Measure";

    /// <summary>The extension schema array property.</summary>
    private const string Schemas = "schemas";

    /// <summary>Only complete named properties with a known value type are registered. A later packet can inherit the type.</summary>
    [Test]
    public void PropertiesUseOwnOrInheritedValueTypes() =>
        Gen.Select(Gen.UInt, Gen.Bool, Gen.Bool).Sample(static (id, inherit, partOne) =>
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"item{id}");
            var schemas = ArrayNode(PdfAXmpNames.PdfAExtension, Schemas);
            var schema = Item();
            schemas.Children.Add(schema);
            schema.Children.Add(new(PdfAXmpNames.PdfASchema, NamespaceUriField, null, SchemaUri));
            var properties = ArrayNode(PdfAXmpNames.PdfASchema, PropertyField);
            schema.Children.Add(properties);
            var item = Item();
            properties.Children.Add(item);
            item.Children.Add(new(PdfAXmpNames.PdfAProperty, NameField, null, name));
            item.Children.Add(new(PdfAXmpNames.PdfAProperty, ValueTypeField, null, TypeName));
            properties.Children.Add(Item());
            var unnamed = Item();
            unnamed.Children.Add(new(PdfAXmpNames.PdfAProperty, NameField, null, "untyped"));
            properties.Children.Add(unnamed);
            var types = ArrayNode(PdfAXmpNames.PdfASchema, ValueTypeField);
            schema.Children.Add(types);
            types.Children.Add(Item());
            var type = Item();
            types.Children.Add(type);
            type.Children.Add(new(PdfAXmpNames.PdfAType, TypeField, null, TypeName));
            var main = Build(schemas, partOne, []);
            schema.Children.RemoveAt(schema.Children.Count - 1);
            var packet = Build(schemas, partOne, inherit ? main : []);
            var value = new PdfAXmpNode(SchemaUri, name, null, name);
            return main[SchemaUri].Defines(value) && main[SchemaUri].Matches(value) && packet[SchemaUri].Defines(value) == inherit
                && !packet[SchemaUri].Defines(new(SchemaUri, "untyped", null, string.Empty));
        });

    /// <summary>A structured type needs both a field definition and a home namespace. Incomplete fields do not count.</summary>
    [Test]
    public void StructuredFieldsNeedNamesTypesAndANamespace() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (fieldName, fieldType, hasUri) =>
        {
            var schemas = ArrayNode(PdfAXmpNames.PdfAExtension, Schemas);
            var schema = Item();
            schemas.Children.Add(schema);
            schema.Children.Add(new(PdfAXmpNames.PdfASchema, NamespaceUriField, null, SchemaUri));
            schema.Children.Add(ArrayNode(PdfAXmpNames.PdfASchema, PropertyField));
            var types = ArrayNode(PdfAXmpNames.PdfASchema, ValueTypeField);
            schema.Children.Add(types);
            var type = Item();
            types.Children.Add(type);
            type.Children.Add(new(PdfAXmpNames.PdfAType, TypeField, null, TypeName));
            if (hasUri)
            {
                type.Children.Add(new(PdfAXmpNames.PdfAType, NamespaceUriField, null, SchemaUri));
            }

            var fields = ArrayNode(PdfAXmpNames.PdfAType, FieldsField);
            type.Children.Add(fields);
            var field = Item();
            fields.Children.Add(field);
            if (fieldName)
            {
                field.Children.Add(new(PdfAXmpNames.PdfAField, NameField, null, "value"));
            }

            if (fieldType)
            {
                field.Children.Add(new(PdfAXmpNames.PdfAField, ValueTypeField, null, "Integer"));
            }

            var table = Build(schemas, false, [])[SchemaUri].Types.Types;
            var found = table.TryGetValue("measure", out var definition);
            return !fieldName || !fieldType
                ? found && definition == PdfAXmpType.AnyText
                : found == hasUri && (!found || (definition!.Kind == PdfAXmpTypeKind.Structure && definition.Fields!["value"] == "Integer"));
        });

    /// <summary>An absent schema identity or a nonarray property list cannot define a namespace.</summary>
    [Test]
    public void IncompleteSchemaIsIgnored() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (container, uri, list) =>
        {
            var schemas = Item();
            schemas.Form = container ? PdfAXmpForm.Array : PdfAXmpForm.None;
            var schema = Item();
            schemas.Children.Add(schema);
            if (uri)
            {
                schema.Children.Add(new(PdfAXmpNames.PdfASchema, NamespaceUriField, null, SchemaUri));
            }

            schema.Children.Add(new(PdfAXmpNames.PdfASchema, PropertyField, null, string.Empty) { Form = list ? PdfAXmpForm.Array : PdfAXmpForm.Struct });
            return Build(schemas, false, []).ContainsKey(SchemaUri) == (container && uri && list);
        });

    /// <summary>Builds a named array field.</summary>
    /// <param name="uri">The namespace.</param>
    /// <param name="name">The local name.</param>
    /// <returns>The array.</returns>
    private static PdfAXmpNode ArrayNode(string uri, string name) => new(uri, name, null, string.Empty) { Form = PdfAXmpForm.Array };

    /// <summary>Builds a structure in an array of schema definitions.</summary>
    /// <returns>The structure.</returns>
    private static PdfAXmpNode Item() => new(null, PdfAXmpNode.ItemName, null, string.Empty) { Form = PdfAXmpForm.Struct };
}
