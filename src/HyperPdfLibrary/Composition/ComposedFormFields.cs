// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Composition;

/// <summary>Turns the form controls a composition placed into field definitions for the form API.</summary>
internal static class ComposedFormFields
{
    /// <summary>Groups the placed controls by name into field definitions.</summary>
    /// <param name="report">The report of the composition.</param>
    /// <returns>The definitions, in the order their first widgets were placed.</returns>
    internal static List<PdfFieldDefinition> CreateDefinitions(PdfComposeReport report)
    {
        var order = new List<string>();
        var groups = new Dictionary<string, List<PdfComposedWidget>>(StringComparer.Ordinal);
        foreach (var widget in report.FormWidgets)
        {
            if (!groups.TryGetValue(widget.Field.Name, out var list))
            {
                list = [];
                groups.Add(widget.Field.Name, list);
                order.Add(widget.Field.Name);
            }

            list.Add(widget);
        }

        var definitions = new List<PdfFieldDefinition>(order.Count);
        foreach (var name in order)
        {
            definitions.Add(CreateDefinition(groups[name], report.FirstPageIndex));
        }

        return definitions;
    }

    /// <summary>Makes the definition of one field.</summary>
    /// <param name="widgets">The widgets of the field, in order.</param>
    /// <param name="firstPage">The index of the composition's first page.</param>
    /// <returns>The definition.</returns>
    private static PdfFieldDefinition CreateDefinition(List<PdfComposedWidget> widgets, int firstPage)
    {
        var field = widgets[0].Field;
        var radio = field.Type == PdfFieldType.RadioButton;
        var placements = new PdfWidgetPlacement[widgets.Count];
        for (var i = 0; i < widgets.Count; i++)
        {
            var widget = widgets[i];

            // Only the buttons of a radio group take their own export value; a check box has one for the whole field.
            placements[i] = new(firstPage + widget.PageNumber - 1, widget.Bounds) { ExportValue = radio ? widget.Field.ExportValue : null };
        }

        var buttons = radio ? ReadButtons(widgets) : new(field.Value, field.Flags);
        var holdsNoValue = field.Type is PdfFieldType.PushButton or PdfFieldType.Signature || (field.Flags & PdfFieldFlags.Password) != 0;
        return new(field.Type, field.Name, placements)
        {
            Tooltip = field.Tooltip,
            Flags = buttons.Flags,
            Value = holdsNoValue ? null : buttons.Value,

            // A push button holds no value; the text it was given is the label on it, as print mode draws it.
            Caption = field.Type == PdfFieldType.PushButton ? field.Value : null,
            IsChecked = field.IsChecked,
            ExportValue = field.Type == PdfFieldType.CheckBox ? field.ExportValue : null,
            Options = [.. field.Options],
            MaxLength = field.MaxLength,
            FontSize = field.FontSize,
        };
    }

    /// <summary>Finds the chosen button of a radio group, and the flags the group needs.</summary>
    /// <param name="widgets">The buttons, in order.</param>
    /// <returns>The chosen export value and the field's flags.</returns>
    private static FieldState ReadButtons(List<PdfComposedWidget> widgets)
    {
        string? selected = null;
        var exports = new HashSet<string>(StringComparer.Ordinal);
        var flags = widgets[0].Field.Flags;
        for (var i = 0; i < widgets.Count; i++)
        {
            var button = widgets[i].Field;

            // A button in a repeated heading or running header is drawn once a page, and its copies switch together.
            if (button.ExportValue is { } export && !exports.Add(export))
            {
                flags |= PdfFieldFlags.RichTextOrRadiosInUnison;
            }

            if (button.IsChecked)
            {
                selected = button.ExportValue ?? $"Choice{i + 1}";
            }
        }

        return new(selected, flags);
    }

    /// <summary>What a field starts with.</summary>
    /// <param name="Value">The value.</param>
    /// <param name="Flags">The flags.</param>
    private readonly record struct FieldState(string? Value, PdfFieldFlags Flags);
}
