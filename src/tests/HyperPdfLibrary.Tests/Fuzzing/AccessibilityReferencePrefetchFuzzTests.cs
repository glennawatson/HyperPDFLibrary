// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that prefetch resolves exactly as many references as the synchronous reader.</summary>
public sealed class AccessibilityReferencePrefetchFuzzTests
{
    /// <summary>The last allowed reference may resolve to a value; one more reference must resolve to null.</summary>
    /// <returns>The asynchronous lookups.</returns>
    [Test]
    public Task ChainsStopAtTheReaderLimit() =>
        Gen.Select(Gen.OneOf(0, 1, PdfLimits.MaxReferenceChain, PdfLimits.MaxReferenceChain + 1), Gen.Int).SampleAsync(static async (length, number) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var leaf = PdfValue.FromInteger(number);
            var root = leaf;
            for (var link = 0; link < length; link++)
            {
                root = PdfValue.FromReference(StoreEditing.Add(doc.Objects, root));
            }

            var resolved = await AccessibilityReferencePrefetch.ResolveAsync(doc.Objects, root, budget.Token);
            await Assert.That(resolved).IsEqualTo(length > PdfLimits.MaxReferenceChain ? PdfValue.Null : leaf);
        });
}
