// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Advertises the length used for range validation without allocating storage for bytes that must not be read.</summary>
/// <param name="length">The file length.</param>
internal sealed class LengthOnlyStream(long length) : MemoryStream
{
    /// <inheritdoc/>
    public override long Length => length;
}
