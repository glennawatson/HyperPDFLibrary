// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the sibling links and descendant counts in the serialized outline.</summary>
public sealed class OutlineWriterFuzzTests
{
    /// <summary>Skipped destination names leave no holes in links or counts.</summary>
    [Test]
    public void OnlyResolvedHeadingsAppearInTheOutline() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (resolved, coordinate) =>
        {
            const int ChildLevel = 2;
            const int Total = 3;
            const string Target = "found";
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(new(null));
            var targets = new Dictionary<string, DestinationPoint>(StringComparer.Ordinal);
            if (resolved)
            {
                targets.Add(Target, new(1, coordinate, coordinate));
            }

            var rootId = OutlineWriter.Write(builder, [new(1, "A", Target), new(ChildLevel, "unused", "missing"), new(ChildLevel, "B", Target), new(1, "C", Target)], targets, [page]);
            if (!resolved)
            {
                return rootId == default;
            }

            builder.CatalogEntries.Set(KnownName.Outlines, PdfValue.FromReference(rootId));
            using var store = StoreOpening.Open(builder.ToArray(), null);
            var root = StoreReading.GetDictionary(store, rootId)!;
            var first = root.GetDictionary(KnownName.First)!;
            var child = first.GetDictionary(KnownName.First)!;
            var last = root.GetDictionary(KnownName.Last)!;
            return root.GetInteger(KnownName.Count) == Total
                && first.GetInteger(KnownName.Count) == 1
                && first.GetRaw(KnownName.Last).AsReference() == first.GetRaw(KnownName.First).AsReference()
                && child.GetRaw(KnownName.Parent).AsReference() == root.GetRaw(KnownName.First).AsReference()
                && last.GetRaw(KnownName.Prev).AsReference() == root.GetRaw(KnownName.First).AsReference()
                && first.GetRaw(KnownName.Next).AsReference() == root.GetRaw(KnownName.Last).AsReference()
                && !child.ContainsKey(KnownName.Next) && !first.ContainsKey(KnownName.Prev) && !last.ContainsKey(KnownName.Next)
                && child.GetArray(KnownName.Dest)!.GetRaw(0).AsReference() == page;
        });
}
