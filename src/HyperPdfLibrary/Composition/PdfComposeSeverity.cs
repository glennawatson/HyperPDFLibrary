// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>How serious a <see cref="PdfComposeDiagnostic"/> is.</summary>
public enum PdfComposeSeverity
{
    /// <summary>Something worth knowing that did not change the content, such as a section that had to start a new page.</summary>
    Information = 0,

    /// <summary>Content was laid out differently from what was asked, but nothing was lost.</summary>
    Warning = 1,

    /// <summary>Content was left out, cut off or could not be resolved.</summary>
    Error = 2,
}
