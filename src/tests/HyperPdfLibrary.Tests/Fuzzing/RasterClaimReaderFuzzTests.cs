// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the length and location of raster claims independently of PDF parsing.</summary>
public sealed class RasterClaimReaderFuzzTests
{
    /// <summary>The maximum returned claim length, excluding the percent sign.</summary>
    private const int ClaimLimit = 32;

    /// <summary>The last marker wins and its text ends at the newline or the read limit.</summary>
    [Test]
    public void LastClaimIsBounded() => Gen.Int[0, FuzzInputs.MaximumTokens].Sample(static length =>
    {
        var claim = $"PDF-raster-{new string('1', length)}";
        var expected = length == 0 ? null : claim[..Math.Min(claim.Length, ClaimLimit)];
        using var terminated = new MemoryPdfByteSource(Encoding.ASCII.GetBytes($"%PDF-raster-old\r%{claim}\nignored"));
        using var unterminated = new MemoryPdfByteSource(Encoding.ASCII.GetBytes($"%{claim}"));
        using var buried = new MemoryPdfByteSource(Encoding.ASCII.GetBytes($"%{claim}\r{new string(' ', RasterClaimReader.TailBytes)}"));
        using var missingVersion = new MemoryPdfByteSource("%PDF-raster-\r"u8.ToArray());
        return RasterClaimReader.Read(terminated) == expected && RasterClaimReader.Read(unterminated) == expected
            && RasterClaimReader.Read(buried) is null && RasterClaimReader.Read(missingVersion) is null;
    });
}
