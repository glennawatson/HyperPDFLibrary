// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Graphics.Jpeg;

/// <summary>The pixel layouts <see cref="JpegEncodeSamples"/> builds.</summary>
internal enum JpegSampleLayout
{
    /// <summary>One grey byte per pixel.</summary>
    Gray8 = 0,

    /// <summary>Red, green and blue bytes.</summary>
    Rgb24 = 1,

    /// <summary>Red, green and blue bytes and an unused byte.</summary>
    Rgbx32 = 2,

    /// <summary>Blue, green, red and alpha bytes.</summary>
    Bgra32 = 3,

    /// <summary>Cyan, magenta, yellow and black bytes.</summary>
    Cmyk32 = 4,
}
