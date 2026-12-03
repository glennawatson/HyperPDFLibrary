// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Draws the footnotes reserved in a column at its foot, under a short separator line.</summary>
internal static class NotePainter
{
    /// <summary>The share of the column width a footnote separator takes.</summary>
    private const float SeparatorShare = 0.33F;

    /// <summary>The width of a footnote separator line, in points.</summary>
    private const float SeparatorWidth = 0.5F;

    /// <summary>The gap in points between a footnote separator and the notes below it.</summary>
    private const float SeparatorGap = 2F;

    /// <summary>The grey level of a footnote separator.</summary>
    private const float SeparatorGray = 0.4F;

    /// <summary>Draws the notes of the column the cursor is in.</summary>
    /// <param name="cursor">The cursor.</param>
    internal static void Draw(FlowCursor cursor)
    {
        if (cursor.ColumnNotes.Count == 0)
        {
            return;
        }

        var page = cursor.Page;
        var env = cursor.Env;
        var top = cursor.BottomBase + cursor.NotesHeight;
        var separatorY = top - SeparatorGap;
        var pen = new PdfPen(PdfCanvasColor.Gray(SeparatorGray), SeparatorWidth);
        page.Commands.Add(new StrokeCommand(null, PdfArtifactKind.Layout, pen, new(cursor.Left, separatorY), new(cursor.Left + (cursor.Width * SeparatorShare), separatorY)));
        var y = top - FlowCursor.NoteSeparatorHeight;
        foreach (var slice in cursor.ColumnNotes)
        {
            var note = slice.Note;
            note.Node ??= env.CreateNode("Note", null);
            for (var i = slice.First; i < slice.First + slice.Count; i++)
            {
                var line = note.Lines[i];
                line.Paragraph.Node ??= env.CreateNode("P", note.Node);
                new LineDrawer(line.Paragraph, line.Line, cursor.Left, y, line.Paragraph.Node, PdfArtifactKind.Layout, page.Commands).Draw();
                y -= line.Height;
            }
        }

        cursor.ColumnNotes.Clear();
    }
}
