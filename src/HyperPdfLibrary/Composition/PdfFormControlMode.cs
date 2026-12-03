// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>How the form controls of a composition are written.</summary>
public enum PdfFormControlMode
{
    /// <summary>Each control is a form field with a widget a reader can fill in.</summary>
    Interactive = 0,

    /// <summary>Each control is drawn as part of the page, with its value, and no form field is made; use it for a print or archive copy.</summary>
    PrintOnly = 1,
}
