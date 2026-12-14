// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the PDF sample shape and marker precedence of JPEG metadata.</summary>
public sealed class JpegInfoFuzzTests
{
    /// <summary>APP14 takes priority, then an explicit transform; only unlabelled or JFIF three-channel data defaults to conversion.</summary>
    [Test]
    public void ColourTransformAndSampleSupport() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, jfif, rgbIds) =>
    {
        const int eightBits = 8;
        const int twelveBits = 12;
        for (var channels = 0; channels <= sizeof(uint) + 1; channels++)
        {
            foreach (var adobe in new[] { -1, 0, 1 })
            {
                var info = new JpegInfo(1 + seed, 1, channels, eightBits, JpegProcess.Sequential, adobe, rgbIds) { HasJfif = jfif };
                var readable = channels is >= 1 and <= sizeof(uint);
                if (info.IsSupported != readable || info.IsPdfCarryable != (readable && channels != sizeof(ushort)) || (info with { Height = 0 }).IsSupported
                    || (info with { Width = 0 }).IsSupported || (info with { Precision = 1 }).IsSupported || (info with { Process = JpegProcess.Lossless }).IsSupported
                    || (info with { Precision = twelveBits }).IsPdfCarryable || (info with { Precision = twelveBits, Process = JpegProcess.Progressive }).IsSupported != readable)
                {
                    return false;
                }

                foreach (var requested in new[] { -1, 0, 1 })
                {
                    var selected = adobe >= 0 ? adobe : requested;
                    var uses = channels is 0x03 or sizeof(uint) && (selected > 0 || (selected == -1 && channels == 0x03 && (jfif || !rgbIds)));
                    if (info.UsesColorTransform(requested) != uses)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });
}
