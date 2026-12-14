// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that growing a cache preserves published values but resetting it removes every value.</summary>
public sealed class StoreCacheFuzzTests
{
    /// <summary>Readers that still hold the old cache see the old object after a larger cache is published.</summary>
    [Test]
    public void GrowPreservesPublishedCache() =>
        Gen.Byte.Sample(static size =>
        {
            var cache = StoreCache.Rent(0);
            try
            {
                StoreCache.Reset(ref cache, 0);
                StoreCache.Grow(ref cache, size + 1);
                var item = new object();
                cache[size] = item;
                var before = cache;
                StoreCache.Grow(ref cache, size);
                if (cache != before)
                {
                    return false;
                }

                StoreCache.Grow(ref cache, before.Length + 1);
                if (cache == before || cache[size] != item || before[size] != item)
                {
                    return false;
                }

                StoreCache.Reset(ref cache, size);
                return cache[size] is null && before[size] == item;
            }
            finally
            {
                StoreCache.Return(cache);
            }
        });
}
