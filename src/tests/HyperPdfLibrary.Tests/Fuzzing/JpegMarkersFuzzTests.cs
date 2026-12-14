// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks marker boundaries, frame classification, deferred height and application marker selection.</summary>
public sealed class JpegMarkersFuzzTests
{
    /// <summary>Recognised frames recover the declared dimensions, component IDs and colour markers without decoding pixels.</summary>
    [Test]
    public void FrameAndApplicationHeaders() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (seed, transform) =>
    {
        var size = (byte)(1 + (seed % byte.MaxValue));
        for (var index = 0; index <= byte.MaxValue; index++)
        {
            var marker = (byte)(seed + index);
            var frame = marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);
            if (JpegMarkers.IsFrame(marker) != frame || JpegMarkers.HasLength(marker) != (marker != 1 && marker is not (>= 0xD0 and <= 0xD9)))
            {
                return false;
            }

            if (!frame)
            {
                continue;
            }

            byte[] data = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x07, .. "JFIF"u8, 0, 0xFF, 0xEE, 0, 0x0E, .. "Adobe"u8, 0, 0, 0, 0, 0, 0, transform,
                0xFF, 0xEE, 0, 0x02, 0xFF, 0xEE, 0, 0x0E, .. "Other"u8, 0, 0, 0, 0, 0, 0, (byte)~transform,
                0xFF, marker, 0, 0x11, 0x08, 0, 0, 0, size, 0x03, (byte)'R', 0, 0, (byte)'G', 0, 0, (byte)'B', 0, 0,
                0xFF, 0xDA, 0, 0x02, 0xFF, 0, 0xFF, 0xFF, 0xDC, 0, 0x04, 0, size, 0xFF, 0xD9, 0, 0x20, 0x0D, 0x0A];
            if (!JpegMarkers.TryReadInfo(data, out var info) || info.Width != size || info.Height != size || !info.HasRgbIds || !info.HasJfif
                || info.AdobeTransform != transform || !JpegMarkers.EndsWithEndOfImage(data) || info.IsPdfCarryable != (marker is >= 0xC0 and <= 0xC2))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Incomplete markers and segment lengths never consume payload beyond the supplied span.</summary>
    [Test]
    public void IncompleteSegmentsAreRejected() => Gen.Byte.Sample(static seed =>
    {
        byte[] tag = [0, 0x02, seed];
        foreach (var offset in new[] { -1, tag.Length, int.MaxValue })
        {
            var at = offset;
            if (JpegMarkers.TryReadSegment(tag, ref at, out _) || at != offset)
            {
                return false;
            }
        }

        byte[][] samples = [[], [0, (byte)(seed & 0x7F)], [0xFF], [0xFF, 0xDC, 0], [0xFF, 0xDC, 0, 1], [0xFF, 0xDC, 0, 0x03, seed],
            [0xFF, 0xDC, 0, 0x04, 0, 0], [0xFF, 0xC0, 0, 0x08, 0x08, 0, 1, 0, 1, 1], [0xFF, 0xC0, 0, 0x03, seed], [0xFF, 0xE0, 0xFF, 0xFE]];
        foreach (var invalid in samples)
        {
            if (JpegMarkers.TryReadInfo(invalid, out _) || JpegMarkers.TryFindDnlHeight(invalid, out _) || JpegMarkers.EndsWithEndOfImage(invalid))
            {
                return false;
            }
        }

        return !JpegMarkers.EndsWithEndOfImage([0, 0xD9]) && !JpegMarkers.EndsWithEndOfImage([0xFF, 1]);
    });
}
