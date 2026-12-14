// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks precedence of local, catalog and predefined metadata property definitions.</summary>
public sealed class PdfAXmpPropertyRulesFuzzTests
{
    /// <summary>No schema for the namespace.</summary>
    private const string Missing = "missing";

    /// <summary>An extension includes the property under test.</summary>
    private const string Defined = "defined";

    /// <summary>A local integer definition wins over catalog text. PDF/A-1 never borrows the catalog's definitions for another packet.</summary>
    [Test]
    public void ALocalDefinitionWinsOverTheMainPacket() =>
        Gen.Select(Gen.OneOf(Missing, "other", Defined), Gen.OneOf(Missing, "other", Defined), Gen.Bool, Gen.Bool, Gen.Bool)
            .Sample(static (own, main, early, integer, named) =>
            {
                const string ns = "urn:example:property";
                var property = new PdfAXmpNode(named ? ns : null, "size", named ? "p" : null, integer ? "1" : "wrong");
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, early ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, budget.Token);
                PdfAXmpPropertyRules.Check(context, new(new(true, "UTF-8", null, [property], null), "attachment", false, Definitions(property, main, "Text"), Definitions(property, own, "Integer")));
                var defined = own == Defined || (!early && main == Defined);
                var matches = defined && (own != Defined || integer);
                return (context.FailureOf(early ? PdfARule.XmpPropertyDefinedPdfA1 : PdfARule.XmpPropertyDefined) is null) == defined
                    && (context.FailureOf(PdfARule.XmpPropertyValueType) is null) == matches;
            });

    /// <summary>Makes a missing schema, a schema for another property, or one defining this property.</summary>
    /// <param name="property">The property under test.</param>
    /// <param name="kind">The definition to make.</param>
    /// <param name="type">The XMP value type.</param>
    /// <returns>The schema definitions in this packet.</returns>
    private static Dictionary<string, PdfAXmpSchemaDefinition> Definitions(PdfAXmpNode property, string kind, string type)
    {
        var definitions = new Dictionary<string, PdfAXmpSchemaDefinition>(StringComparer.Ordinal);
        if (kind != Missing)
        {
            var schema = new PdfAXmpSchemaDefinition(PdfAXmpSchemaTable.BaseTypes);
            schema.Register(new(property.Namespace, kind == Defined ? property.Name : "other-property"), type);
            definitions.Add(property.Namespace ?? string.Empty, schema);
        }

        return definitions;
    }
}
