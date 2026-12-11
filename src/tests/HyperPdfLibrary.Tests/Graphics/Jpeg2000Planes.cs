// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>Decodes the component planes of a JPEG 2000 file with HyperCodecs, so tests can compare written samples exactly.</summary>
internal static class Jpeg2000Planes
{
    /// <summary>Decodes every component plane at full resolution.</summary>
    /// <param name="data">A JP2 file or raw codestream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>One array of samples per component, in codestream order.</returns>
    internal static int[][] Decode(byte[] data, CancellationToken cancellationToken)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(data, cancellationToken);
        var planes = new Jpeg2000ComponentPlane[metadata.Components];
        var layout = Jpeg2000Decoder.GetPlanarInformation(data, planes, cancellationToken);
        var samples = new int[layout.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(data, samples, cancellationToken);
        var result = new int[planes.Length][];
        for (var c = 0; c < planes.Length; c++)
        {
            var plane = planes[c];
            result[c] = samples.AsSpan(plane.SampleOffset, plane.Size.Width * plane.Size.Height).ToArray();
        }

        return result;
    }
}
