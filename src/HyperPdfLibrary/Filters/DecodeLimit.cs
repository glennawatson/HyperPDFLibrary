// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Filters;

/// <summary>The output bound and whether exceeding it must fail the document rather than keep partial output.</summary>
/// <param name="Bytes">The size limit; zero selects the library default.</param>
/// <param name="Configured">Whether the document requests a strict limit.</param>
internal readonly record struct DecodeLimit(int Bytes, bool Configured)
{
    /// <summary>Gets the effective byte limit.</summary>
    internal int Length => Bytes == 0 ? PdfLimits.MaxDecodedLength : Bytes;

    /// <summary>Creates a bounded buffer, reserving capacity only when a positive estimate is available.</summary>
    /// <param name="expected">The estimated decoded length, or zero.</param>
    /// <returns>A buffer with this limit.</returns>
    internal PooledBuffer CreateBuffer(int expected)
    {
        var capacity = Math.Min(expected, Length);
        var buffer = capacity > 0 ? new PooledBuffer(capacity) : default;
        buffer.Limit = this;
        return buffer;
    }
}
