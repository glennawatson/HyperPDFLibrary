// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Document;

/// <summary>
/// The names of the four process inks, as <see cref="PdfDocumentColorants"/> reports them and as a renderer's hidden or
/// proofed colorants are named. A spot ink is named by its own Separation or DeviceN name.
/// </summary>
public static class PdfProcessColorants
{
    /// <summary>Gets the name of the Cyan process ink.</summary>
    public static string Cyan => ContentColorants.Cyan;

    /// <summary>Gets the name of the Magenta process ink.</summary>
    public static string Magenta => ContentColorants.Magenta;

    /// <summary>Gets the name of the Yellow process ink.</summary>
    public static string Yellow => ContentColorants.Yellow;

    /// <summary>Gets the name of the Black process ink.</summary>
    public static string Black => ContentColorants.Black;
}
