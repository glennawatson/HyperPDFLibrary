// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>The lines of a footnote drawn at the foot of one column: all of it, or the part that fits with the rest carried on.</summary>
/// <param name="Note">The note.</param>
/// <param name="First">The first line drawn.</param>
/// <param name="Count">The number of lines drawn.</param>
/// <param name="Height">The room the lines take.</param>
[DebuggerDisplay("NoteSlice: {Note.Label} lines {First}+{Count}")]
internal readonly record struct NoteSlice(LaidOutNote Note, int First, int Count, float Height)
{
    /// <summary>Gets a value indicating whether the slice ends the note.</summary>
    internal bool IsEnd => First + Count >= Note.Lines.Count;

    /// <summary>Gets the rest of the note after this slice.</summary>
    /// <returns>The rest.</returns>
    internal NoteSlice Rest()
    {
        var first = First + Count;
        var count = Note.Lines.Count - first;
        return new(Note, first, count, Note.Measure(first, count));
    }
}
