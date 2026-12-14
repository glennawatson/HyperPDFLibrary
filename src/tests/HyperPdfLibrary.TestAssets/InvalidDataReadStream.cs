// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.TestAssets;

/// <summary>A seekable input that reports damaged data when a consumer attempts to read it.</summary>
/// <param name="content">The bytes whose length the source advertises.</param>
public sealed class InvalidDataReadStream(byte[] content) : MemoryStream(content, false)
{
    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">The source data cannot be read.</exception>
    public override int Read(Span<byte> buffer) => throw new InvalidDataException("The underlying data is damaged.");

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
}
