// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

extern alias PdfLibrary;
extern alias SkiaRenderer;

using CsCheck;
using Pool = PdfLibrary::HyperPdfLibrary.Rendering.ReusableSlots<byte[]>;
using SkiaPool = SkiaRenderer::HyperPdfLibrary.Rendering.ReusableSlots<byte[]>;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ownership of items offered, taken, cleared or replaced during selection.</summary>
public sealed class ReusableSlotsFuzzTests
{
    /// <summary>The most idle items retained in a sample.</summary>
    private const int MaximumSlots = 16;

    /// <summary>A full pool drops the excess item and never gives the same item out twice.</summary>
    [Test]
    public void CapacityLimitsRetainedItems() => Gen.Int[0, MaximumSlots].Sample(static capacity =>
    {
        var pool = new Pool(capacity);
        var skiaPool = new SkiaPool(capacity);
        var items = new HashSet<byte[]>();
        for (var index = 0; index < capacity; index++)
        {
            var item = new byte[1];
            _ = items.Add(item);
            if (!pool.Offer(item) || !skiaPool.Offer(item))
            {
                return false;
            }
        }

        if (pool.Offer([]) || skiaPool.Offer([]))
        {
            return false;
        }

        while (pool.Take() is { } retained)
        {
            if (!items.Remove(retained) || !ReferenceEquals(retained, skiaPool.Take()))
            {
                return false;
            }
        }

        return items.Count == 0 && skiaPool.Take() is null;
    });

    /// <summary>A matching caller cannot claim the replacement for an item taken during the predicate.</summary>
    [Test]
    public void MatchingTakeCannotClaimAReplacement() => FuzzInputs.Bytes.Sample(static original =>
    {
        var pool = new Pool();
        var skiaPool = new SkiaPool();
        return ChecksReplacement(original, pool.Offer, pool.Take, pool.Take, pool.Clear)
            && ChecksReplacement(original, skiaPool.Offer, skiaPool.Take, skiaPool.Take, skiaPool.Clear);
    });

    /// <summary>Replaces the selected candidate before the outer take claims it.</summary>
    /// <param name="original">The item initially retained.</param>
    /// <param name="offer">Offers an item.</param>
    /// <param name="take">Takes any item.</param>
    /// <param name="select">Takes an item matching the predicate.</param>
    /// <param name="clear">Drops idle items.</param>
    /// <returns>Whether ownership was preserved.</returns>
    private static bool ChecksReplacement(byte[] original, Func<byte[], bool> offer, Func<byte[]?> take, Func<byte[], Func<byte[], byte[], bool>, byte[]?> select, Action clear)
    {
        var replacement = new byte[original.Length];
        if (!offer(original))
        {
            return false;
        }

        var taken = select(original, (candidate, expected) =>
            ReferenceEquals(candidate, expected) && ReferenceEquals(take(), expected) && offer(replacement));
        if (taken is not null || select(original, ReferenceEquals) is not null)
        {
            return false;
        }

        taken = select(replacement, ReferenceEquals);
        if (!ReferenceEquals(taken, replacement) || !offer(original))
        {
            return false;
        }

        clear();
        return take() is null;
    }
}
