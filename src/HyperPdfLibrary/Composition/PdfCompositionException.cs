// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>Thrown by a strict composition whose layout has notes at or above <see cref="PdfComposeOptions.StrictSeverity"/>. No page was added to the document.</summary>
[DebuggerDisplay("PdfCompositionException: {Message}")]
public sealed class PdfCompositionException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="PdfCompositionException"/> class.</summary>
    public PdfCompositionException()
        : this("The composition failed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PdfCompositionException"/> class.</summary>
    /// <param name="message">The message.</param>
    public PdfCompositionException(string message)
        : base(message) => Report = new(0, []);

    /// <summary>Initializes a new instance of the <see cref="PdfCompositionException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public PdfCompositionException(string message, Exception innerException)
        : base(message, innerException) => Report = new(0, []);

    /// <summary>Initializes a new instance of the <see cref="PdfCompositionException"/> class.</summary>
    /// <param name="report">What the layout found, with the notes that made it fail.</param>
    public PdfCompositionException(PdfComposeReport report)
        : base(Describe(report)) => Report = report;

    /// <summary>Gets what the layout found. Its page count is the number of pages the layout came to; none of them were added.</summary>
    public PdfComposeReport Report { get; }

    /// <summary>Writes the message for a failed report.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The message.</returns>
    private static string Describe(PdfComposeReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Diagnostics.Count == 0
            ? "The composition failed."
            : $"The composition failed with {report.Diagnostics.Count} notes; the first is: {report.Diagnostics[0].Message}";
    }
}
