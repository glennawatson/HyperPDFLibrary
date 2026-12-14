// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lookup of structure elements through a page's parent-tree key and marked content id.</summary>
public sealed class PdfAParentTreeFuzzTests
{
    /// <summary>A page may lack either its structure tree root or the root's parent tree.</summary>
    [Test]
    public void MissingParentTreeHasNoOwner() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (root, mcid) =>
        {
            using var doc = StructureDocuments.Open(root ? "/StructTreeRoot << >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            return PdfAParentTree.Element(new(doc, PdfALevel.PdfA2B, budget.Token), 0, mcid) is null;
        });

    /// <summary>Only integer keys and element dictionaries count. Cycles and a dangling last key cannot manufacture an owner.</summary>
    [Test]
    public void ParentArraysPreserveMarkedContentIndexes() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(-1, 0, 1), Gen.Bool).Sample(static (nested, cycle, present, mcid, valid) =>
        {
            const string pairs = "/Nums [/wrong 0 0 [false 5 0 R] 1]";
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /ParentTree << {(nested ? "/Kids [null 4 0 R]" : pairs)} >> >>",
                $"<< {pairs} {(cycle ? "/Kids [4 0 R]" : string.Empty)} >>",
                valid ? "<< /S /P >>" : "false");
            using var budget = FuzzInputs.Budget();
            var found = PdfAParentTree.Element(new(doc, PdfALevel.PdfA2B, budget.Token), present ? 0 : 1, mcid);
            return present && mcid == 1 && valid ? found?.IsName(KnownName.S, KnownName.P) == true : found is null;
        });
}
