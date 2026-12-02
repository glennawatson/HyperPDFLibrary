// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Graphics.Jpeg;

/// <summary>Reads gradient JPEGs, their decoded samples, and quality tables made with an independent JPEG implementation.</summary>
internal static class ReferenceJpegFiles
{
    /// <summary>Reads a fixture built with ImageMagick and libjpeg.</summary>
    /// <param name="name">The fixture file name, including its extension.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The fixture bytes.</returns>
    /// <exception cref="InvalidOperationException">The fixture was not embedded.</exception>
    internal static async ValueTask<byte[]> ReadAsync(string name, CancellationToken cancellationToken)
    {
        await using var stream = typeof(ReferenceJpegFiles).Assembly.GetManifestResourceStream($"HyperPdfLibrary.Tests.Jpeg.{name}")
            ?? throw new InvalidOperationException($"Missing JPEG fixture: {name}");
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }
}
