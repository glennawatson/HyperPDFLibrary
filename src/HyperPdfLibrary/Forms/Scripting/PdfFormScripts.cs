// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Forms.Scripting;

/// <summary>Reads the scripts of a page's form fields as scripts the sandbox can run.</summary>
public static class PdfFormScripts
{
    /// <summary>Adds the scripts of the form fields on a page.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="output">Receives one entry for each field that has a script of any kind; a page out of range adds none.</param>
    public static void GetFieldScripts(PdfDocument document, int pageIndex, List<FieldScripts> output)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        if ((uint)pageIndex >= (uint)document.PageCount)
        {
            return;
        }

        List<PdfWidgetScripts> widgets = [];
        PdfFormReading.GetScripts(PdfDocumentForms.GetForm(document), pageIndex, widgets);

        // Fields of a form repeat the same few scripts, so each text is recognised once for the page.
        Dictionary<string, FormScript> recognised = [with(StringComparer.Ordinal)];
        foreach (var widget in widgets)
        {
            FieldScripts scripts = new(
                widget.PageIndex,
                widget.Index,
                widget.Name,
                Recognise(recognised, widget.Keystroke),
                Recognise(recognised, widget.Format),
                Recognise(recognised, widget.Validate),
                Recognise(recognised, widget.Calculate));
            if (scripts.HasAny)
            {
                output.Add(scripts);
            }
        }
    }

    /// <summary>Recognises a script's text, once for each different text.</summary>
    /// <param name="recognised">The scripts recognised so far by their text.</param>
    /// <param name="javaScript">The script's text, or <see langword="null"/> when the field has none.</param>
    /// <returns>The script.</returns>
    private static FormScript Recognise(Dictionary<string, FormScript> recognised, string? javaScript)
    {
        if (string.IsNullOrWhiteSpace(javaScript))
        {
            return FormScript.None;
        }

        if (recognised.TryGetValue(javaScript, out var script))
        {
            return script;
        }

        script = FormScript.Parse(javaScript);
        recognised[javaScript] = script;
        return script;
    }
}
