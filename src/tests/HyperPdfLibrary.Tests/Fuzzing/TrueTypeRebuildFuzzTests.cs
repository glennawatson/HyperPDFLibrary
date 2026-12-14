// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a TrueType program with a damaged table directory is never rebuilt.</summary>
public sealed class TrueTypeRebuildFuzzTests
{
    /// <summary>The bytes of the header of a font.</summary>
    private const int HeaderSize = 12;

    /// <summary>The bytes of one table record.</summary>
    private const int RecordSize = 16;

    /// <summary>The most tables declared.</summary>
    private const int MaximumTables = 32;

    /// <summary>Where the table count sits.</summary>
    private const int CountOffset = 4;

    /// <summary>The scaler type of a TrueType font.</summary>
    private const uint ScalerType = 0x00010000;

    /// <summary>A directory that ends before its first record is refused.</summary>
    [Test]
    public void DirectoriesCutShortAreRefused() =>
        Gen.Select(Gen.Int[1, MaximumTables], Gen.Int[0, RecordSize - 1]).Sample(static (count, present) =>
        {
            var font = new byte[HeaderSize + present];
            BinaryPrimitives.WriteUInt32BigEndian(font, ScalerType);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(CountOffset), (ushort)count);
            var rebuild = new TrueTypeRebuild(font, CancellationToken.None);
            try
            {
                return !rebuild.TryRead(new(), false);
            }
            finally
            {
                rebuild.Dispose();
            }
        });
}
