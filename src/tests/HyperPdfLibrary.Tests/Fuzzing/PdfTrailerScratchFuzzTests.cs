// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that trailer scratch storage never carries entries across leases.</summary>
public sealed class PdfTrailerScratchFuzzTests
{
    /// <summary>Clearing entries does not depend on whether the pool keeps the dictionary.</summary>
    [Test]
    public void RentalsHaveNoPreviousEntries() =>
        Gen.Byte.Sample(static count =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { Context = PdfOpenContext.Create(new()) };
            default(PdfTrailerScratch).Dispose();
            PdfDictionary previous;
            using (var first = PdfTrailerScratch.Rent(store))
            {
                previous = first.Dictionary;
                for (var i = 0; i < count; i++)
                {
                    previous.Set(store.Names.Intern($"Key{i}"), PdfValue.FromInteger(i));
                }
            }

            using var next = PdfTrailerScratch.Rent(store);
            return previous.Count == 0 && next.Dictionary.Count == 0;
        });
}
