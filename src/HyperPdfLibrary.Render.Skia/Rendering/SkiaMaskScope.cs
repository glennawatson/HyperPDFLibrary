// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Graphics;
using SkiaSharp;

namespace HyperPdfLibrary.Rendering;

/// <summary>Describes a native soft-mask layer opened around one painting operation.</summary>
/// <param name="Mask">The mask of the open layer, or null when no layer was needed.</param>
/// <param name="Bounds">The native layer bounds.</param>
internal readonly record struct SkiaMaskScope(PdfSoftMask? Mask, SKRect Bounds);
