// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/A colour space resolution through aliases, array families and pattern dictionaries.</summary>
public sealed class PdfAColorSpacesFuzzTests
{
    /// <summary>The built-in pattern colour space.</summary>
    private const string PatternName = "/Pattern";

    /// <summary>A shading pattern dictionary.</summary>
    private const string Shading = "<< /PatternType 2 >>";

    /// <summary>The longest path through singleton pattern wrappers.</summary>
    private const int PatternBound = 16;

    /// <summary>A pattern can be named, wrapped, or described by a tiling or shading dictionary. An overlong chain is not a pattern.</summary>
    [Test]
    public void PatternWrappersPreserveOnlyValidLeaves() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Int[0, PatternBound + 1],
            Gen.Const(shape.Pick(
                [PatternName, "[/Pattern /DeviceRGB]", "<< /PatternType 1 >>", Shading, "<< /PatternType 3 >>", "true", "[]", "[/DeviceRGB /Pattern]"])))).Sample(
                static (depth, leaf) =>
                {
                    using var doc = StructureDocuments.Open($"/P {new string('[', depth)}{leaf}{new string(']', depth)}");
                    using var budget = FuzzInputs.Budget();
                    var valid = leaf is PatternName or "[/Pattern /DeviceRGB]" or "<< /PatternType 1 >>" or Shading;
                    return PdfAColorSpaces.IsPattern(doc.Catalog.Get(KnownName.P), budget.Token) == (depth < PatternBound && valid);
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Default spaces replace device spaces exactly once. With no resources an unknown spelling is still invalid.</summary>
    [Test]
    public void DeviceDefaultsAreAppliedAtMostOnce() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Gray", "RGB", "CMYK")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (suffix, provided, alreadyDefault, withResources) =>
        {
            using var doc = StructureDocuments.Open(provided ? $"/ColorSpace << /Default{suffix} [/Lab << >>] >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
            var names = doc.Objects.Names;
            var name = names.Intern($"Device{suffix}");
            var resources = withResources ? doc.Catalog : null;
            var replacement = PdfAColorSpaces.DefaultFor(walk, resources, name);
            return replacement == (provided && withResources ? names.Intern($"Default{suffix}") : default)
                && PdfAColorSpaces.FromResource(walk, resources, name, alreadyDefault) == (provided && withResources && !alreadyDefault ? PdfAColorSpaceKind.Other : PdfAColorSpaceKind.Device)
                && PdfAColorSpaces.FromResource(walk, resources, names.Intern("Unknown"u8), false) == PdfAColorSpaceKind.Invalid;
        });

    /// <summary>Both names and arrays may refer to other spaces. Cycles, empty arrays and unsupported objects are invalid.</summary>
    [Test]
    public void AliasesResolveToTheirFamily() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                [
                "/Loop", "[/Loop]", "true", "[]", "<< /PatternType 0 >>", Shading, PatternName, "/DeviceGray", "[/Pattern 0]", "[/CalCMYK 0]",
                "[/DeviceRGB 0]", "[/Separation 0]", "[/Indexed 0]", "[/ICCBased 0]", "[/CalRGB 0]", "[/CalGray 0]", "[/DeviceN 0]", "[/Lab 0]",
            ])),
            Gen.Const(shape.Flag()))).Sample(
                static (value, wrapper) =>
                {
                    using var doc = StructureDocuments.Open($"/ColorSpace << /First /Loop /Loop {(wrapper ? $"[{value}]" : value)} >>");
                    using var budget = FuzzInputs.Budget();
                    var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
                    var expected = value switch
                    {
                        Shading or PatternName or "[/Pattern 0]" => PdfAColorSpaceKind.Pattern,
                        "/DeviceGray" or "[/CalCMYK 0]" => PdfAColorSpaceKind.Device,
                        "/Loop" or "[/Loop]" or "true" or "[]" or "<< /PatternType 0 >>" or "[/DeviceRGB 0]" => PdfAColorSpaceKind.Invalid,
                        _ => PdfAColorSpaceKind.Other,
                    };
                    return PdfAColorSpaces.FromResource(walk, doc.Catalog, doc.Objects.Names.Intern("First"u8), false) == expected;
                },
                iter: FuzzInputs.CombinedCases);
}
