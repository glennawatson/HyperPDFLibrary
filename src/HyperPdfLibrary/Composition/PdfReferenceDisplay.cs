// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>What a <see cref="PdfCrossReference"/> shows.</summary>
public enum PdfReferenceDisplay
{
    /// <summary>The caption's kind and number, such as Figure 2; for a heading, its text; for another target, its page number.</summary>
    Label = 0,

    /// <summary>The caption's number alone, such as 2.</summary>
    Number = 1,

    /// <summary>The caption's or heading's text.</summary>
    Text = 2,

    /// <summary>The number the target's page shows, in that page's number format.</summary>
    Page = 3,
}
