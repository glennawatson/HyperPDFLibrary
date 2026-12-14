// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks namespace role-map traversal across encodings, document name tables and the depth boundary.</summary>
public sealed class AccessibilityNamespaceMapFuzzTests
{
    /// <summary>The maximum number of mappings visited.</summary>
    private const int Limit = 32;

    /// <summary>A structure type outside the standard namespaces.</summary>
    private const string PrivateType = "PrivateType";

    /// <summary>One unresolved extra hop is reported as a cycle; a shorter chain must actually revisit a namespace.</summary>
    [Test]
    public void AcyclicChainsStopAtTheirLastMapping() =>
        Gen.Select(Gen.Int[1, Limit + Limit], Gen.Bool).Sample(static (length, circular) =>
        {
            using var doc = PdfDocumentReader.Open(NamespaceRoleMapPdfs.Build(length, circular), null);
            using var budget = FuzzInputs.Budget();
            var start = StructureDocuments.Dictionary(doc, NamespaceRoleMapPdfs.FirstNamespace);
            var expected = circular || length > Limit + 1 ? NamespaceMapProblem.Cycle : NamespaceMapProblem.None;
            return AccessibilityNamespaceMap.Read(start, "X", budget.Token) == expected;
        });

    /// <summary>Equivalent URI encodings identify one namespace. The type spelling, not its document-local index, decides the result.</summary>
    [Test]
    public void CrossingStoresPreservesTypeBytes() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (sameType, sameUri, markedFirst, markedSecond) =>
        {
            using var first = StructureDocuments.Open(string.Empty);
            using var second = StructureDocuments.Open(string.Empty);
            var source = new PdfDictionary(first.Objects);
            var destination = new PdfDictionary(second.Objects);
            source.Set(source.Key("NS"), PdfValue.FromString(UriBytes(markedFirst, true)));
            destination.Set(destination.Key("NS"), PdfValue.FromString(UriBytes(markedSecond, sameUri)));
            var original = first.Objects.Names.Intern(PrivateType);
            var mapped = sameType ? original : first.Objects.Names.Intern("OtherType"u8);
            _ = second.Objects.Names.Intern("DifferentOrder"u8);
            PdfArray entry = new(first.Objects, [PdfValue.FromName(mapped), PdfValue.FromDictionary(destination)]);
            var map = new PdfDictionary(first.Objects);
            map.Set(original, PdfValue.FromArray(entry));
            source.Set(source.Key("RoleMapNS"), PdfValue.FromDictionary(map));
            using var budget = FuzzInputs.Budget();
            var repeat = sameType ? NamespaceMapProblem.Cycle : NamespaceMapProblem.SameNamespace;
            return AccessibilityNamespaceMap.Read(source, PrivateType, budget.Token) == (sameUri ? repeat : NamespaceMapProblem.None)
                && !AccessibilityNamespaceMap.SameType(null, original, second.Objects, mapped)
                && !AccessibilityNamespaceMap.SameType(first.Objects, original, null, mapped);
        });

    /// <summary>Direct, incomplete and mistyped map entries end a chain without a cycle.</summary>
    [Test]
    public void InvalidTargetsStopTraversal() =>
        Gen.OneOf("/P", "[]", "[/P]", "[0 << >>]", "[/P false]", "[/P << /NS (other) /RoleMapNS << /P [] >> >>]").Sample(static entry =>
        {
            using var doc = StructureDocuments.Open(string.Empty, $"<< /NS (first) /RoleMapNS << /P {entry} >> >>");
            using var budget = FuzzInputs.Budget();
            var start = StructureDocuments.Dictionary(doc, NamespaceRoleMapPdfs.FirstNamespace);
            return AccessibilityNamespaceMap.Read(start, "P", budget.Token) == NamespaceMapProblem.None
                && AccessibilityNamespaceMap.Read(start, "Missing", budget.Token) == NamespaceMapProblem.None
                && AccessibilityNamespaceMap.Read(doc.Catalog, "P", budget.Token) == NamespaceMapProblem.None;
        });

    /// <summary>Encodes a one-letter namespace identifier as a PDF text string.</summary>
    /// <param name="marked">Whether to encode in UTF-16BE.</param>
    /// <param name="matching">Whether to use the first namespace's letter.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] UriBytes(bool marked, bool matching)
    {
        var letter = matching ? (byte)'x' : (byte)'y';
        return marked ? [0xFE, 0xFF, 0, letter] : [letter];
    }
}
