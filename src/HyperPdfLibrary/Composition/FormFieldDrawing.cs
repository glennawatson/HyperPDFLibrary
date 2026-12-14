// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Composition;

/// <summary>Draws a form control as print: a box with its value or mark, tagged with the print field attributes.</summary>
internal static class FormFieldDrawing
{
    /// <summary>The width of the box's outline in points.</summary>
    private const float BorderWidth = 0.75F;

    /// <summary>The gap between the box and its text in points.</summary>
    private const float Padding = 2F;

    /// <summary>The radius of a radio button's dot as a fraction of the button's half width.</summary>
    private const float DotScale = 0.5F;

    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>The grey of the outline.</summary>
    private const float OutlineGray = 0.4F;

    /// <summary>The thickness of a check mark as a fraction of the box's height.</summary>
    private const float CheckThickness = 0.1F;

    /// <summary>The points of a check mark as fractions of the box's width and height.</summary>
    private static readonly PdfPoint[] CheckPoints = [new(0.2F, 0.5F), new(0.42F, 0.25F), new(0.8F, 0.78F)];

    /// <summary>Draws a control.</summary>
    /// <param name="field">The control.</param>
    /// <param name="box">Its box, with the bottom left corner at the origin.</param>
    /// <param name="format">The formatting of the text round it.</param>
    /// <param name="parent">The paragraph's or link's node, or <see langword="null"/>.</param>
    /// <param name="artifact">The kind of artifact when there is no node.</param>
    /// <returns>The commands.</returns>
    /// <exception cref="InvalidOperationException">The formatting has no typeface.</exception>
    internal static List<DrawCommand> Print(PdfFormField field, PdfCanvasBox box, ResolvedCharacter format, StructNode? parent, PdfArtifactKind artifact)
    {
        var isMark = field.Type is PdfFieldType.CheckBox or PdfFieldType.RadioButton;
        var node = CreateNode(field, parent, isMark);
        var kind = node is null ? artifact : PdfArtifactKind.Layout;
        var pen = new PdfPen(PdfCanvasColor.Gray(OutlineGray), BorderWidth);
        var path = field.Type == PdfFieldType.RadioButton
            ? new PdfComponentPath().Ellipse(box.X + (box.Width * Half), box.Y + (box.Height * Half), box.Width * Half, box.Height * Half)
            : new PdfComponentPath().Rectangle(box.X, box.Y, box.Width, box.Height);
        List<DrawCommand> commands = [new PathCommand(node, kind, path, null, pen)];
        if (isMark)
        {
            AddMark(commands, field, box, format, node, kind);
            return commands;
        }

        // A password is never written into the file, printed or not.
        var text = (field.Flags & PdfFieldFlags.Password) != 0 ? string.Empty : field.Value ?? string.Empty;
        if (text.Length == 0)
        {
            return commands;
        }

        var font = format.GetFamily().Select(false, false);
        var size = field.FontSize is > 0F and var fixedSize ? fixedSize : MathF.Max(1F, MathF.Min(format.Size, box.Height - Padding - Padding));
        var baseline = box.Y + ((box.Height - font.GetAscent(size)) * Half);
        commands.Add(new TextCommand(node, kind, font, size, format.Color, box.X + Padding, baseline, text));
        return commands;
    }

    /// <summary>Makes the structure node of a control, with its role and state for assistive technology.</summary>
    /// <param name="field">The control.</param>
    /// <param name="parent">The paragraph's or link's node, or <see langword="null"/>.</param>
    /// <param name="isMark">Whether the control is a check box or radio button.</param>
    /// <returns>The node, or <see langword="null"/> when the document is not tagged.</returns>
    private static StructNode? CreateNode(PdfFormField field, StructNode? parent, bool isMark)
    {
        if (parent is null)
        {
            return null;
        }

        var role = field.Type switch
        {
            PdfFieldType.CheckBox => "cb",
            PdfFieldType.RadioButton => "rb",
            PdfFieldType.PushButton => "pb",
            _ => "tv",
        };
        string? state = null;
        if (isMark)
        {
            state = field.IsChecked ? "on" : "off";
        }

        var options = PdfTagOptions.Default with { AlternativeText = field.Tooltip ?? field.Name, PrintField = new PdfPrintFieldAttributes(role, state, field.Tooltip) };
        return new("Form", parent, options);
    }

    /// <summary>Draws the mark of a checked check box or radio button.</summary>
    /// <param name="commands">Where the commands go.</param>
    /// <param name="field">The control.</param>
    /// <param name="box">Its box.</param>
    /// <param name="format">The formatting of the text round it.</param>
    /// <param name="node">The structure node, or <see langword="null"/>.</param>
    /// <param name="kind">The kind of artifact when there is no node.</param>
    private static void AddMark(List<DrawCommand> commands, PdfFormField field, PdfCanvasBox box, ResolvedCharacter format, StructNode? node, PdfArtifactKind kind)
    {
        if (!field.IsChecked)
        {
            return;
        }

        if (field.Type == PdfFieldType.RadioButton)
        {
            var dot = new PdfComponentPath().Ellipse(box.X + (box.Width * Half), box.Y + (box.Height * Half), box.Width * Half * DotScale, box.Height * Half * DotScale);
            commands.Add(new PathCommand(node, kind, dot, format.Color, null));
            return;
        }

        var check = new PdfComponentPath();
        foreach (var point in CheckPoints)
        {
            var x = box.X + (box.Width * point.X);
            var y = box.Y + (box.Height * point.Y);
            _ = check.Count == 0 ? check.MoveTo(x, y) : check.LineTo(x, y);
        }

        commands.Add(new PathCommand(node, kind, check, null, new PdfPen(format.Color, MathF.Max(1F, box.Height * CheckThickness))));
    }
}
