// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which catalog entries may be repaired using evidence from the same document.</summary>
public sealed class PdfUaCatalogRepairFuzzTests
{
    /// <summary>The number of generated variations of each catalog.</summary>
    private const int Samples = 36;

    /// <summary>Repair changes the flag in place and preserves other entries, including in indirect preference dictionaries.</summary>
    /// <param name="preferences">How the catalog holds the preference dictionary.</param>
    [Test]
    [Arguments("")]
    [Arguments("/ViewerPreferences 4 0 R")]
    [Arguments("/ViewerPreferences << /Direction /R2L >>")]
    public void FlagsKeepExistingPreferences(string preferences) =>
        Gen.Bool.Sample(
            tree =>
            {
                var root = tree ? "/StructTreeRoot << /K [] >>" : string.Empty;
                using var document = StructureDocuments.Open($"{root} {preferences}", "<< /Direction /R2L >>");
                var store = document.Objects;
                using var edit = StoreTransactions.BeginTransaction(store, "Set catalog flags");
                PdfUaCatalogRepair.Repair(document, edit, [PdfUaRequirement.DisplayDocTitle, PdfUaRequirement.Marked]);
                edit.Commit();
                var viewer = store.Catalog.GetDictionary(KnownName.ViewerPreferences)!;
                return viewer.GetBoolean(store.Names.Intern("DisplayDocTitle"u8))
                    && (store.Catalog.GetDictionary(KnownName.MarkInfo)?.GetBoolean(store.Names.Intern("Marked"u8)) == true) == tree
                    && store.Catalog.GetRaw(KnownName.ViewerPreferences).IsReference == preferences.Contains("4 0 R", StringComparison.Ordinal)
                    && (viewer.NameText("Direction") == "R2L") == (preferences.Length > 0);
            },
            iter: Samples);

    /// <summary>An unresolvable or non-reference trailer root cannot be edited as a catalog.</summary>
    [Test]
    public void CatalogMustBeReplaceable() =>
        Gen.Bool.Sample(
            static reference =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var root = reference ? PdfValue.FromReference(new(int.MaxValue, 0)) : PdfValue.FromInteger(1);
                store.Trailer.Set(KnownName.Root, root);
                using var edit = StoreTransactions.BeginTransaction(store, "Check root");
                PdfUaCatalogRepair.Repair(document, edit, [PdfUaRequirement.Language]);
                return edit.ChangedCount == 0;
            },
            iter: Samples);

    /// <summary>Metadata language wins over a descendant's language. Absent or blank evidence cannot supply a language.</summary>
    [Test]
    public void UsesFirstAvailableLanguage() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("fr", "ja", "ar")),
            Gen.Const(shape.Pick(string.Empty, "  ", " en-NZ ")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (child, metadata, tree, includePacket) =>
            {
                var packet = AccessibilityPdfs.Packet(1, false).Replace("</rdf:Description>", $"<dc:language>{metadata}</dc:language></rdf:Description>", StringComparison.Ordinal);
                var spec = new AccessibilitySpec
                {
                    Tree = tree,
                    Lang = string.Empty,
                    Xmp = includePacket ? packet : null,
                    Layout = (pdf, parent) => AccessibilityPdfs.Kids(pdf.Element("P", parent, $"/K 0 /Lang ({child})")),
                };
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var edit = StoreTransactions.BeginTransaction(document.Objects, "Supply the catalog language");
                PdfUaCatalogRepair.Repair(document, edit, [PdfUaRequirement.Language]);
                edit.Commit();
                var fallback = tree ? child : null;
                var expected = includePacket && !string.IsNullOrWhiteSpace(metadata) ? metadata.Trim() : fallback;
                return document.Objects.Catalog.GetText(KnownName.Lang) == expected;
            },
            iter: Samples);

    /// <summary>Only real child elements consume the bounded search; an empty element kid is not a language source.</summary>
    [Test]
    public void SearchHonoursElementBudget() =>
        Gen.OneOf(-1, 0, 1).Sample(
            static initial =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var root = new PdfStructureElement(document.Catalog, default, null);
                root.AddKid(new(PdfStructureKidKind.Element, null, -1, -1, default, default));
                root.AddKid(new(PdfStructureKidKind.MarkedContent, null, 0, 0, default, default));
                var budget = initial;
                return PdfUaCatalogRepair.FindElementLanguage(root, ref budget) is null && budget == Math.Min(initial, 0);
            },
            iter: Samples);
}
