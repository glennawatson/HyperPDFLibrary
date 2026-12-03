// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A clip path in the root's user space.</summary>
/// <param name="Segments">The path.</param>
/// <param name="EvenOdd">Whether the clip uses the even-odd rule.</param>
[DebuggerDisplay("SvgClip: {Segments.Count} segments")]
internal sealed record SvgClip(List<SvgSegment> Segments, bool EvenOdd);
