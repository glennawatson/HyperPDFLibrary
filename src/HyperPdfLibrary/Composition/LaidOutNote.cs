// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A footnote's text laid out and ready to draw at the foot of its column, whole or split over several.</summary>
[DebuggerDisplay("LaidOutNote: {Label}, {Height} pt")]
internal sealed class LaidOutNote
{
    /// <summary>Initializes a new instance of the <see cref="LaidOutNote"/> class.</summary>
    /// <param name="label">The note's number as written.</param>
    /// <param name="paragraphs">The note's paragraphs.</param>
    internal LaidOutNote(string label, List<LaidOutParagraph> paragraphs)
    {
        Label = label;
        Paragraphs = paragraphs;
        var height = 0F;
        foreach (var paragraph in paragraphs)
        {
            for (var i = 0; i < paragraph.Lines.Count; i++)
            {
                var lineHeight = paragraph.Lines[i].Height + (i == paragraph.Lines.Count - 1 ? paragraph.Style.SpaceAfter : 0F);
                Lines.Add(new(paragraph, paragraph.Lines[i], lineHeight));
                height += lineHeight;
            }
        }

        Height = height;
    }

    /// <summary>Gets the note's number as written.</summary>
    internal string Label { get; }

    /// <summary>Gets the note's paragraphs.</summary>
    internal List<LaidOutParagraph> Paragraphs { get; }

    /// <summary>Gets every line of the note, in order, with the room it takes.</summary>
    internal List<NoteLine> Lines { get; } = [];

    /// <summary>Gets the height of the note with the space after its paragraphs.</summary>
    internal float Height { get; }

    /// <summary>Gets or sets the structure node of the note, made when it is first drawn so its parts on several pages share it.</summary>
    internal StructNode? Node { get; set; }

    /// <summary>Gets a slice of the whole note.</summary>
    /// <returns>The slice.</returns>
    internal NoteSlice Whole() => new(this, 0, Lines.Count, Height);

    /// <summary>Gets the height of some lines.</summary>
    /// <param name="first">The first line.</param>
    /// <param name="count">The number of lines.</param>
    /// <returns>The height in points.</returns>
    internal float Measure(int first, int count)
    {
        var height = 0F;
        for (var i = first; i < first + count; i++)
        {
            height += Lines[i].Height;
        }

        return height;
    }

    /// <summary>Counts the lines from one that fit a height.</summary>
    /// <param name="first">The first line.</param>
    /// <param name="room">The height.</param>
    /// <returns>The number of lines.</returns>
    internal int CountFit(int first, float room)
    {
        var count = 0;
        var used = 0F;
        for (var i = first; i < Lines.Count && used + Lines[i].Height <= room; i++)
        {
            used += Lines[i].Height;
            count++;
        }

        return count;
    }
}
