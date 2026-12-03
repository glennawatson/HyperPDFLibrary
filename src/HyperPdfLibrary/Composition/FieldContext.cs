// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;

namespace HyperPdfLibrary.Composition;

/// <summary>The values fields show on one page.</summary>
/// <param name="DisplayNumber">The number the page shows.</param>
/// <param name="NumberFormat">How the page number is written.</param>
/// <param name="PageCount">The number of pages in the document.</param>
/// <param name="SectionNumber">The number of the section, from 1.</param>
/// <param name="SectionPageCount">The number of pages in the section.</param>
/// <param name="Now">The date and time of the composition.</param>
/// <param name="Title">The document's title, or <see langword="null"/>.</param>
/// <param name="Author">The document's author, or <see langword="null"/>.</param>
[DebuggerDisplay("FieldContext: page {DisplayNumber} of {PageCount}")]
internal sealed record FieldContext(
    int DisplayNumber,
    PdfNumberFormat NumberFormat,
    int PageCount,
    int SectionNumber,
    int SectionPageCount,
    DateTimeOffset Now,
    string? Title,
    string? Author)
{
    /// <summary>The date format used when a date field names none.</summary>
    private const string DefaultDateFormat = "yyyy-MM-dd";

    /// <summary>Gets the page's place among the composed pages, counted from 1.</summary>
    internal int PhysicalNumber { get; init; } = 1;

    /// <summary>Gets the pass the values belong to, told when a field shows a count only a later pass knows for sure; <see langword="null"/> once the counts are final.</summary>
    internal LayoutShared? Shared { get; init; }

    /// <summary>Writes what a field shows.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The text.</returns>
    internal string GetText(PdfField field)
    {
        if (field.Kind is PdfFieldKind.PageCount or PdfFieldKind.SectionPageCount && Shared is { } shared)
        {
            // The count shown is the one the pass before found, so the layout is run again until it stops changing.
            shared.UsesForwardValues = true;
        }

        return field.Kind switch
        {
            PdfFieldKind.PageNumber => NumberText.Format(DisplayNumber, field.NumberFormat ?? NumberFormat),
            PdfFieldKind.Date => Now.ToString(field.DateFormat ?? DefaultDateFormat, CultureInfo.InvariantCulture),
            PdfFieldKind.Title => Title ?? string.Empty,
            PdfFieldKind.Author => Author ?? string.Empty,
            _ => NumberText.Format(GetCount(field.Kind), field.NumberFormat ?? PdfNumberFormat.Decimal),
        };
    }

    /// <summary>Gets the number a counting field shows.</summary>
    /// <param name="kind">The field's kind.</param>
    /// <returns>The number.</returns>
    private int GetCount(PdfFieldKind kind) => kind switch
    {
        PdfFieldKind.PageCount => PageCount,
        PdfFieldKind.SectionNumber => SectionNumber,
        PdfFieldKind.SectionPageCount => SectionPageCount,
        _ => PhysicalNumber,
    };
}
