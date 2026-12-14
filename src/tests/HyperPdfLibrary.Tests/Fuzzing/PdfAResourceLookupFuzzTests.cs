// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the order and type checks used to resolve graphics resource names.</summary>
public sealed class PdfAResourceLookupFuzzTests
{
    /// <summary>A missing resource dictionary and a dictionary without the category both leave the name undefined.</summary>
    [Test]
    public void MissingScopeCannotSupplyAResource() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (empty, page) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
            var resources = empty ? doc.Catalog : null;
            var state = new PdfAContentState(new(resources, true, false, page, resources), PdfAGraphicsSnapshot.Initial, "scope");
            return PdfAResourceLookup.Find(walk, state, KnownName.Font, KnownName.F).IsNull && walk.Context.FailureOf(PdfARule.ContentUndefinedResources) is not null;
        });

    /// <summary>Only recognized font and XObject subtypes resolve; a default device space takes precedence over its built-in definition.</summary>
    [Test]
    public void ResourceLookupChecksTheResolvedType() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Type1", "MMType1", "TrueType", "Type3", "Type0", "Form", "Image", "PS", "Other")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (type, xobject, dictionary, calibrated) =>
            {
                var category = xobject ? KnownName.XObject : KnownName.Font;
                var value = dictionary ? $"<< /Subtype /{type} >>" : "1";
                using var doc = StructureDocuments.Open($"/{category} << /Item {value} >> {(calibrated ? "/ColorSpace << /DefaultRGB [/CalRGB << >>] >>" : string.Empty)}");
                using var budget = FuzzInputs.Budget();
                var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
                var state = new PdfAContentState(new(doc.Catalog, true, false, true, null), PdfAGraphicsSnapshot.Initial, "direct");
                var item = PdfAResourceLookup.Find(walk, state, category, doc.Objects.Names.Intern("Item"u8));
                var allowed = xobject ? type is "Form" or "Image" or "PS" : type is "Type1" or "MMType1" or "TrueType" or "Type3" or "Type0";
                return !item.IsNull == (allowed && dictionary) && (PdfAResourceLookup.FindColorSpace(walk, state, KnownName.DeviceRGB) == PdfAColorSpaceKind.Device) != calibrated;
            });

    /// <summary>Nested content prefers its local dictionary. The reader reports an inherited resource only when a valid fallback was actually used.</summary>
    [Test]
    public void ResourcesUseFirstValidDefinition() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(KnownName.XObject, KnownName.Font, KnownName.Pattern, KnownName.ExtGState)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(
                static (category, localValid, pageValid, isPage, hasPage, inherited) =>
                {
                    var valid = category switch
                    {
                        KnownName.Font => "<< /Subtype /MMType1 >>",
                        KnownName.XObject => "<< /Subtype /PS >>",
                        KnownName.Pattern => "<< /PatternType 1 >>",
                        _ => "true",
                    };
                    using var doc = StructureDocuments.Open($"/P << /{category} << /Item {(pageValid ? valid : "null")} >> >> /K << /{category} << /Item {(localValid ? valid : "null")} >> >>");
                    var local = doc.Catalog.GetDictionary(KnownName.K);
                    var page = doc.Catalog.GetDictionary(KnownName.P);
                    using var budget = FuzzInputs.Budget();
                    var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
                    var state = new PdfAContentState(new(page, hasPage, inherited, isPage, local), PdfAGraphicsSnapshot.Initial, "resource");
                    var found = PdfAResourceLookup.Find(walk, state, category, doc.Objects.Names.Intern("Item"u8));
                    var fromLocal = !isPage && localValid;
                    var fromPage = !fromLocal && hasPage && pageValid;
                    return found.IsNull == (!fromLocal && !fromPage) && (walk.Context.FailureOf(PdfARule.ContentUndefinedResources) is null) == !found.IsNull
                        && (walk.Context.FailureOf(PdfARule.ContentInheritedResources) is not null) == (fromPage && (!isPage || inherited));
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Built-in device spaces are never reported as inherited. A calibrated space obtained from a fallback is.</summary>
    [Test]
    public void ColourSpacesDistinguishBuiltInAndInheritedNames() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (device, inLocal, hasPage, inPage, nested) =>
        {
            const string calibrated = "/ColorSpace << /Item [/Lab << >>] >>";
            using var doc = StructureDocuments.Open($"/K << {(inLocal ? calibrated : string.Empty)} >> /P << {(inPage ? calibrated : string.Empty)} >>");
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
            var scope = new PdfAResourceScope(doc.Catalog.GetDictionary(KnownName.P), hasPage, true, !nested, doc.Catalog.GetDictionary(KnownName.K));
            var state = new PdfAContentState(scope, PdfAGraphicsSnapshot.Initial, "space");
            var name = device ? PdfName.FromKnownName(KnownName.DeviceRGB) : doc.Objects.Names.Intern("Item"u8);
            var kind = PdfAResourceLookup.FindColorSpace(walk, state, name);
            var local = nested && inLocal;
            var page = hasPage && inPage && !local;
            return (kind == PdfAColorSpaceKind.Device) == device && (kind != PdfAColorSpaceKind.Invalid) == (local || page || device)
                && (walk.Context.FailureOf(PdfARule.ContentInheritedResources) is not null) == (!device && page);
        });
}
