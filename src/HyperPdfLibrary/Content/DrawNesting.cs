// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Content;

/// <summary>
/// The forms, patterns and Type 3 glyph procedures being drawn, shared by an interpreter and the interpreters it starts. A
/// stream may not draw itself, and one run draws a bounded number of them, so a damaged file cannot multiply the work
/// without end.
/// </summary>
[DebuggerDisplay("DrawNesting: {_active.Count} active, {_drawn} drawn")]
internal sealed class DrawNesting
{
    /// <summary>The streams being drawn, outermost first.</summary>
    private readonly List<PdfStream> _active = [with(PdfLimits.MaxDrawDepth)];

    /// <summary>The number of streams drawn.</summary>
    private int _drawn;

    /// <summary>Starts drawing a stream.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns><see langword="false"/> when it is being drawn already, or the run has drawn all it may.</returns>
    internal bool TryEnter(PdfStream stream)
    {
        // The limit is the one the stream's document was opened with.
        var maximum = stream.Dictionary.Owner?.Context?.MaximumNestedDraws ?? PdfLimits.MaxNestedDraws;
        if (_drawn >= maximum || _active.Contains(stream))
        {
            return false;
        }

        _drawn++;
        _active.Add(stream);
        return true;
    }

    /// <summary>Finishes drawing the stream started last.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Leave() => _active.RemoveAt(_active.Count - 1);

    /// <summary>Forgets everything, for a new run.</summary>
    internal void Clear()
    {
        _active.Clear();
        _drawn = 0;
    }
}
