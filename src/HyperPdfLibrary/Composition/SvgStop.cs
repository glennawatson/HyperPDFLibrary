// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>A stop of an SVG gradient.</summary>
/// <param name="Offset">Where the stop is, from 0 to 1.</param>
/// <param name="Color">The colour, as red, green and blue from 0 to 1.</param>
[DebuggerDisplay("SvgStop: {Offset}")]
internal readonly record struct SvgStop(float Offset, Vector3 Color);
