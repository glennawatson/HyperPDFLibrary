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
        var placements = new PdfWidgetPlacement[widgets.Count];
        string? selected = null;
        for (var i = 0; i < widgets.Count; i++)
        {
            var widget = widgets[i];
            placements[i] = new(firstPage + widget.PageNumber - 1, widget.Bounds) { ExportValue = widget.Field.ExportValue };
            if (field.Type == PdfFieldType.RadioButton && widget.Field.IsChecked)
            {
                selected = widget.Field.ExportValue ?? $"Choice{i + 1}";
            }
        }

        return new(field.Type, field.Name, placements)
        {
            Tooltip = field.Tooltip,
            Flags = field.Flags,
            Value = field.Type == PdfFieldType.RadioButton ? selected : field.Value,
            IsChecked = field.IsChecked,
            ExportValue = field.Type == PdfFieldType.CheckBox ? field.ExportValue : null,
            Options = [.. field.Options],
            MaxLength = field.MaxLength,
            FontSize = field.FontSize,
        };
    }
}
