// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;
using static HyperPdfLibrary.Conformance.PdfAXmpExtensionDefinitions;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks extension schema containers, property descriptions and fields without requiring a particular XML spelling.</summary>
public sealed class PdfAExtensionSchemaRulesFuzzTests
{
    /// <summary>An unknown field or prefix.</summary>
    private const string Other = "other";

    /// <summary>The extension schema container.</summary>
    private const string Schemas = "schemas";

    /// <summary>The standard extension prefix.</summary>
    private const string ExtensionPrefix = "pdfaExtension";

    /// <summary>The schema description's standard prefix.</summary>
    private const string Schema = "pdfaSchema";

    /// <summary>An extension need not declare value types. If it declares them, the sequence may use the standard prefix or no prefix.</summary>
    [Test]
    public void OptionalValueTypesCanBeAbsent() =>
        Gen.Select(Gen.Bool, Gen.OneOf(null, Schema, Other)).Sample(static (present, prefix) =>
        {
            var container = new PdfAXmpNode(PdfAXmpNames.PdfAExtension, Schemas, ExtensionPrefix, string.Empty) { Form = PdfAXmpForm.Array };
            var schema = Item(container);
            if (present)
            {
                _ = Collection(schema, PdfAXmpNames.PdfASchema, ValueTypeField, prefix, true);
            }

            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfAExtensionSchemaRules.Check(context, new(new(true, null, null, [], container), Schema, true, [], []));
            return (context.FailureOf(PdfARule.ExtensionSchemaValueTypes) is null) == (!present || prefix is null or Schema);
        });

    /// <summary>Only an unordered bag with the prescribed prefix is a valid schema container.</summary>
    [Test]
    public void ContainerFormAndPrefixMustBothMatch() =>
        Gen.Select(Gen.OneOf(PdfAXmpForm.None, PdfAXmpForm.Array, PdfAXmpForm.Array | PdfAXmpForm.Ordered, PdfAXmpForm.Array | PdfAXmpForm.Alternate), Gen.Bool)
            .Sample(static (form, correct) =>
            {
                var node = new PdfAXmpNode(PdfAXmpNames.PdfAExtension, Schemas, correct ? ExtensionPrefix : "extension", string.Empty) { Form = form };
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                PdfAExtensionSchemaRules.Check(context, new(new(true, null, null, [], node), "metadata", true, [], []));
                return (context.FailureOf(PdfARule.ExtensionContainer) is null) == (form == PdfAXmpForm.Array && correct);
            });

    /// <summary>Each description level reports its own missing fields. Unknown fields and malformed property categories have separate rules.</summary>
    [Test]
    public void NestedDefinitionsRetainTheirFieldRules() =>
        Gen.Select(Gen.OneOf("internal", "external", Other), Gen.OneOf("Text", "Unregistered"), Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool)
            .Sample(static (classification, type, qualified, ordered, knownField, includeNamespace) =>
            {
                var container = new PdfAXmpNode(PdfAXmpNames.PdfAExtension, Schemas, ExtensionPrefix, string.Empty) { Form = PdfAXmpForm.Array };
                var schema = Item(container);
                if (includeNamespace)
                {
                    schema.Children.Add(new(PdfAXmpNames.PdfASchema, NamespaceUriField, Schema, "urn:test"));
                }

                var properties = Collection(schema, PdfAXmpNames.PdfASchema, PropertyField, qualified ? Schema : null, ordered);
                var property = Item(properties);
                property.Children.Add(new(PdfAXmpNames.PdfAProperty, "category", "pdfaProperty", classification));
                property.Children.Add(new(PdfAXmpNames.PdfAProperty, ValueTypeField, "pdfaProperty", type));
                var types = Collection(schema, PdfAXmpNames.PdfASchema, ValueTypeField, "custom", ordered);
                var value = Item(types);
                var field = Item(Collection(value, PdfAXmpNames.PdfAType, FieldsField, "pdfaType", ordered));
                field.Children.Add(new(qualified ? PdfAXmpNames.PdfAField : "urn:other", knownField ? NameField : "extra", "pdfaField", "field"));
                field.Children.Add(new(PdfAXmpNames.PdfAField, "description", "pdfaField", string.Empty) { Form = PdfAXmpForm.Struct });
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                PdfAExtensionSchemaRules.Check(context, new(new(true, null, null, [], container), "packet", true, [], Build(container, false, [])));
                return (context.FailureOf(PdfARule.ExtensionUndefinedFields) is null) == (qualified && knownField)
                    && (context.FailureOf(PdfARule.ExtensionPropertyCategory) is null) == (classification != Other)
                    && (context.FailureOf(PdfARule.ExtensionPropertyValueType) is null) == (type == "Text")
                    && (context.FailureOf(PdfARule.ExtensionSchemaProperties) is null) == ordered && context.FailureOf(PdfARule.ExtensionSchemaValueTypes) is not null
                    && context.FailureOf(PdfARule.ExtensionFieldDescription) is not null && (context.FailureOf(PdfARule.ExtensionSchemaNamespaceUri) is null) == includeNamespace;
            });

    /// <summary>Adds an array entry to a schema description.</summary>
    /// <param name="parent">The description.</param>
    /// <param name="uri">The field namespace.</param>
    /// <param name="key">The field name.</param>
    /// <param name="prefix">The prefix in the packet.</param>
    /// <param name="ordered">Whether the collection is a sequence.</param>
    /// <returns>The collection.</returns>
    private static PdfAXmpNode Collection(PdfAXmpNode parent, string uri, string key, string? prefix, bool ordered)
    {
        var node = new PdfAXmpNode(uri, key, prefix, string.Empty) { Form = ordered ? PdfAXmpForm.Array | PdfAXmpForm.Ordered : PdfAXmpForm.Array };
        parent.Children.Add(node);
        return node;
    }

    /// <summary>Adds a structure to an array.</summary>
    /// <param name="parent">The array.</param>
    /// <returns>The structure.</returns>
    private static PdfAXmpNode Item(PdfAXmpNode parent)
    {
        var node = new PdfAXmpNode(null, PdfAXmpNode.ItemName, null, string.Empty) { Form = PdfAXmpForm.Struct };
        parent.Children.Add(node);
        return node;
    }
}
