// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Forms.Detection;

/// <summary>The size of a greyscale picture whose rows may be longer than they are wide.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Stride">The bytes from the start of one row to the start of the next.</param>
[DebuggerDisplay("PdfGreyImageSize: {Width}x{Height}, stride {Stride}")]
public readonly record struct PdfGreyImageSize(int Width, int Height, int Stride);
