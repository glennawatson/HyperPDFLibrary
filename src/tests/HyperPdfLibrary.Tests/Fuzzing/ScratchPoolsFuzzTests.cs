// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks retention, reuse and isolation of document-owned scratch pools.</summary>
public sealed class ScratchPoolsFuzzTests
{
    /// <summary>The largest byte array served by the shared pool.</summary>
    private const int SmallLimit = 64 * 1024;

    /// <summary>The number of large arrays an owner keeps per type.</summary>
    private const int LargeSlots = 12;

    /// <summary>The number of working objects that fit in an object pool.</summary>
    private const int ObjectSlots = 4;

    /// <summary>The amount by which a near-fit array exceeds the requested length.</summary>
    private const int Spare = 16;

    /// <summary>A late publication is disposed or dropped on the post-offer check, even after the owner's trim has finished.</summary>
    [Test]
    public void LateReturnsDoNotSurviveClose() =>
        Gen.Byte.Sample(static value =>
        {
            var owner = new ScratchPools();

            // Unregistered slots let the owner's close finish without draining them, just like slots filled after that drain.
            var objects = new ScratchObjects<MemoryStream>(owner);
            var slots = new ScratchSlots<byte[]>(owner);
            using var stream = new MemoryStream([value]);
            var offered = objects.Offer(stream) && slots.Offer([value]);
            owner.Close();
            objects.TrimIfClosed(owner);
            slots.TrimIfClosed(owner);
            return offered && !stream.CanRead && objects.Take() is null && slots.Take() is null;
        });

    /// <summary>Common and uncommon pools remain distinct, stable, and owned by one document.</summary>
    [Test]
    public void PoolsAreLocalAndStable() =>
        Gen.Byte.Sample(static size =>
        {
            var owner = new ScratchPools();
            var other = new ScratchPools();
            var bytes = owner.Bytes;
            var ints = owner.Ints;
            var shorts = owner.Get<short>();
            var flags = owner.Get<bool>();
            var words = owner.Get<long>();
            var small = bytes.Rent(size);
            bytes.Return(small);
            var references = owner.Get<string>();
            var strings = references.Rent(size + 1);
            strings[0] = nameof(PoolsAreLocalAndStable);
            references.Return(strings);
            return bytes == owner.Bytes && ints == owner.Ints && bytes == owner.Get<byte>() && ints == owner.Get<int>()
                && shorts == owner.Get<short>() && flags == owner.Get<bool>() && words == owner.Get<long>() && bytes != other.Bytes
                && owner.Budget == ScratchPools.DefaultBudget && owner.RetainedBytes == 0;
        });

    /// <summary>A request takes the smallest near fit even if larger or unusable candidates were returned first.</summary>
    [Test]
    public void LargeArraysUseSmallestFit() =>
        Gen.Byte.Sample(
            static extra =>
            {
                var length = SmallLimit + Spare + extra;
                var owner = new ScratchPools();
                var pool = owner.Bytes;
                var tooSmall = new byte[length - 1];
                var tooBig = new byte[length + length];
                var larger = new byte[length + Spare];
                var best = new byte[length];
                pool.Return(tooSmall);
                pool.Return(tooBig);
                pool.Return(larger);
                pool.Return(best);
                pool.Return(new byte[length + 1]);
                var found = pool.Rent(length);
                var next = pool.Rent(length);
                var allocated = pool.Rent(tooBig.Length + 1);
                var result = found == best && next.Length == length + 1 && allocated.Length > tooBig.Length;
                owner.Close();
                return result && owner.RetainedBytes == 0;
            },
            iter: Spare);

    /// <summary>The slot count, byte budget and owner's lifetime each bound retention independently.</summary>
    [Test]
    public void BudgetsAndCloseBoundRetention() =>
        Gen.Byte.Sample(
            static extra =>
            {
                var owner = new ScratchPools();
                var length = SmallLimit + extra + 1;
                var pool = owner.Bytes;
                for (var i = 0; i <= LargeSlots; i++)
                {
                    pool.Return(new byte[length]);
                }

                var atCapacity = owner.RetainedBytes == LargeSlots * length;
                owner.Budget = length - 1;
                var trimmed = owner.RetainedBytes == 0;
                pool.Return(pool.Rent(length), true);
                var overBudget = owner.RetainedBytes;
                owner.Budget = ScratchPools.DefaultBudget;
                var references = owner.Get<string>();
                var active = references.Rent(length);
                active[0] = nameof(BudgetsAndCloseBoundRetention);
                references.Return(active);
                var reused = references.Rent(length);
                var cleared = active == reused && reused[0] is null;
                owner.Close();
                references.Return(reused);
                return atCapacity && trimmed && overBudget == 0 && cleared && owner.RetainedBytes == 0;
            },
            iter: Spare);

    /// <summary>Full and closed pools decline new objects; closing disposes only the objects the pool took.</summary>
    [Test]
    public void WorkingObjectsRespectOwnership() =>
        Gen.Byte.Sample(static value =>
        {
            var owner = new ScratchPools();
            var objects = owner.Objects<MemoryStream>();
            var slots = owner.Slots<byte[]>();
            var streams = Enumerable.Range(0, ObjectSlots).Select(_ => new MemoryStream([value])).ToArray();
            foreach (var stream in streams)
            {
                if (!objects.Offer(stream) || !slots.Offer([value]))
                {
                    return false;
                }
            }

            using var spare = new MemoryStream();
            var full = !objects.Offer(spare) && !slots.Offer([value]);
            var first = objects.Take()!;
            var returned = objects.Offer(first);
            owner.Close();
            return full && returned && Array.TrueForAll(streams, static stream => !stream.CanRead) && !objects.Offer(spare) && !slots.Offer([value])
                && slots.Take() is null && objects.Take() is null && slots == owner.Slots<byte[]>() && objects == owner.Objects<MemoryStream>()
                && slots == owner.Register<ScratchSlots<byte[]>>(static _ => throw new InvalidOperationException());
        });
}
