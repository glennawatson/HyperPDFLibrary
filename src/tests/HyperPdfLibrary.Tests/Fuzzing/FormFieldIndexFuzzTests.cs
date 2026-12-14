// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the field index on unnamed, shared, deeply nested and cyclic field dictionaries.</summary>
public sealed class FormFieldIndexFuzzTests
{
    /// <summary>Duplicate object references and invalid roots do not change the discovered hierarchy.</summary>
    [Test]
    public void IndexStopsAtCyclesAndTheNestingLimit() =>
        Gen.Select(Gen.Bool, Gen.Int[1, PdfLimits.MaxNesting + 1]).Sample(static (cyclic, depth) =>
        {
            using var doc = StructureDocuments.Open("/AcroForm << /Fields [null 4 0 R 4 0 R] >>", "<< /Kids [] >>");
            using var budget = FuzzInputs.Budget();
            var root = doc.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!.GetRaw(1);
            var current = StoreReading.Resolve(doc.Objects, root).AsDictionary()!;
            for (var i = 1; i < depth; i++)
            {
                var child = new PdfDictionary(doc.Objects);
                child.Set(KnownName.T, PdfValue.FromString("part"u8.ToArray()));
                current.Set(KnownName.Kids, PdfValue.FromArray(new(doc.Objects, [PdfValue.FromDictionary(child)])));
                current = child;
            }

            if (cyclic)
            {
                current.Set(KnownName.Kids, PdfValue.FromArray(new(doc.Objects, [root])));
            }

            var index = FormFieldIndex.Build(doc, budget.Token);
            var subtree = new List<FormFieldNode>();
            FormFieldIndex.CollectSubtree(index.Roots.Single(), subtree);
            return index.All.Count == Math.Min(depth, PdfLimits.MaxNesting) && subtree.SequenceEqual(index.All)
                && ReferenceEquals(index.Find(string.Empty), index.Roots[0]) && index.ByNumber.Count == 1;
        });
}
