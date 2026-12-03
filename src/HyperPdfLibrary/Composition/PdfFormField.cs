// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A form control in the text of a paragraph or a table cell: a text field, check box, radio button, choice or signature
/// placeholder, which the layout gives a place like a word. With <see cref="PdfFormControlMode.Interactive"/>, the report lists
/// each field with its widgets' pages and boxes in reading order, ready for <see cref="PdfComposer.AddFormFields(HyperPdfLibrary.Document.PdfDocument, PdfComposeReport, CancellationToken)"/>,
/// which makes them with the library's form API once the document is saved and opened. Controls with the same name are one
/// field with several widgets; radio buttons with the same name are one group. With <see cref="PdfFormControlMode.PrintOnly"/>
/// the control is drawn as a box with its value. No JavaScript is added.
/// </summary>
/// <param name="Type">The kind of control.</param>
/// <param name="Name">The field's name, which stays the same when the document is saved and opened again.</param>
[DebuggerDisplay("PdfFormField: {Type} {Name}")]
public sealed record PdfFormField(PdfFieldType Type, string Name) : PdfInline
{
    /// <summary>The default width of a text field or choice in points.</summary>
    private const float DefaultWidth = 144F;

    /// <summary>The default height of a field in points.</summary>
    private const float DefaultHeight = 16F;

    /// <summary>Gets the width in points; check boxes and radio buttons are usually as wide as they are tall.</summary>
    public float Width { get; init; } = DefaultWidth;

    /// <summary>Gets the height in points.</summary>
    public float Height { get; init; } = DefaultHeight;

    /// <summary>Gets the label assistive technology reads for the field (<c>/TU</c>); <see langword="null"/> uses the name.</summary>
    public string? Tooltip { get; init; }

    /// <summary>Gets the field flags, such as required or read only.</summary>
    public PdfFieldFlags Flags { get; init; }

    /// <summary>Gets the field's value: the text of a text field or the chosen option.</summary>
    public string? Value { get; init; }

    /// <summary>Gets a value indicating whether a check box or radio button starts checked.</summary>
    public bool IsChecked { get; init; }

    /// <summary>Gets the export value of a check box or this radio button, or <see langword="null"/> for the default.</summary>
    public string? ExportValue { get; init; }

    /// <summary>Gets the choices of a combo box or list box.</summary>
    public IReadOnlyList<PdfFieldOption> Options { get; init; } = [];

    /// <summary>Gets the most characters a text field takes; zero for no limit.</summary>
    public int MaxLength { get; init; }

    /// <summary>Gets the size of the field's text, or <see langword="null"/> for the default.</summary>
    public float? FontSize { get; init; }

    /// <summary>Gets how the control sits against the text.</summary>
    public PdfInlineAlignment Alignment { get; init; } = PdfInlineAlignment.Bottom;
}
