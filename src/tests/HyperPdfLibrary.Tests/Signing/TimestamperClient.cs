// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Signing;

/// <summary>Lets the library ask the test timestamp authority for tokens.</summary>
/// <param name="authority">The authority.</param>
[DebuggerDisplay("TimestamperClient")]
internal sealed class TimestamperClient(TestTimestampAuthority authority) : IPdfTimestampClient
{
    /// <inheritdoc/>
    public int EstimatedTokenSize => 0;

    /// <inheritdoc/>
    public ValueTask<byte[]> TimestampAsync(ReadOnlyMemory<byte> hash, PdfDigestMethod digest, CancellationToken cancellationToken) =>
        authority.TimestampHashAsync(hash, CmsDigests.Oid(PdfSigningDigests.ToCms(digest)), cancellationToken);
}
