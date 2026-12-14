// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperPdfLibrary.Graphics.Colors;

/// <summary>The byte order and accelerated vector widths available to a CMYK converter.</summary>
/// <param name="LittleEndian">Whether a native pixel word has its first byte in the low bits.</param>
/// <param name="Narrow">Whether 128-bit vectors are accelerated.</param>
/// <param name="Medium">Whether 256-bit vectors are accelerated.</param>
/// <param name="Wide">Whether 512-bit vectors are accelerated.</param>
internal readonly record struct CmykVectorSupport(bool LittleEndian, bool Narrow, bool Medium, bool Wide)
{
    /// <summary>Gets the vector capabilities of the current process.</summary>
    internal static CmykVectorSupport Current => new(BitConverter.IsLittleEndian, Vector128.IsHardwareAccelerated, Vector256.IsHardwareAccelerated, Vector512.IsHardwareAccelerated);
}
