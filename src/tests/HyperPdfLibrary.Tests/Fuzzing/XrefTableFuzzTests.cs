// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks precedence of in-use, compressed and free entries as incremental and hybrid sections are read.</summary>
public sealed class XrefTableFuzzTests
{
    /// <summary>A committed free entry hides older definitions, but a free entry discarded from a hybrid section does not.</summary>
    [Test]
    public void CommittedFreeEntriesHideOnlyOlderObjects() =>
        Gen.Select(Gen.Byte, Gen.UShort, Gen.Bool, Gen.Bool).Sample(static (key, generation, newer, hybrid) =>
        {
            var number = key + 1;
            var table = new XrefTable();
            table.CommitFree();
            table.DiscardFree();
            if (newer)
            {
                table.Set(number, XrefEntryType.InFile, generation, 0);
            }

            table.NoteFree(number, generation);
            if (hybrid)
            {
                table.DiscardFree();
            }

            table.CommitFree();
            table.SetIfMissing(number, XrefEntryType.Compressed, 1, generation);
            var freed = !hybrid && !newer;
            var older = hybrid && !newer;
            var expected = newer ? XrefEntryType.InFile : XrefEntryType.Free;
            return table.Size == number + 1 && table.GetType(number) == (older ? XrefEntryType.Compressed : expected)
                && table.GetFreeGeneration(number) == (freed ? generation : 0) && table.GetDetail(number) == (older ? generation : 0)
                && (!newer || table.GetLocation(number) == generation);
        });

    /// <summary>Out-of-range object numbers do not grow the table or disturb existing entries and stream offsets.</summary>
    [Test]
    public void InvalidObjectNumbersAreIgnored() =>
        Gen.Select(Gen.Byte, Gen.Long, Gen.Bool).Sample(static (index, offset, negative) =>
        {
            var table = new XrefTable();
            var invalid = negative ? -1 - index : PdfLimits.MaxObjectNumber + 1 + index;
            table.Set(invalid, XrefEntryType.InFile, offset, index);
            table.SetIfMissing(invalid, XrefEntryType.Compressed, offset, index);
            table.NoteFree(invalid, index);
            table.NoteFree(0, index);
            table.CommitFree();
            table.AddObjectStream(offset);
            table.AddObjectStream(index);
            return table.Size == 0 && table.GetType(invalid) == XrefEntryType.Free && table.GetFreeGeneration(invalid) == 0
                && table.ObjectStreams.SequenceEqual([offset, index]);
        });
}
