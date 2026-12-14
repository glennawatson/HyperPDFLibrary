// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Layers;

namespace HyperPdfLibrary.Document;

/// <summary>Reads and updates optional content layers.</summary>
public static class PdfDocumentLayers
{
    /// <summary>Gets the document's layers and their visibility.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The document's optional content state.</returns>
    public static PdfOptionalContent GetOptionalContent(PdfDocument document) =>
        Volatile.Read(ref document.State.OptionalContent) ?? GetOrCreate(document);

    /// <summary>Reads the current layer objects and publishes their starting version together with the layer set.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The layer set, including one another reader published first.</returns>
    internal static PdfOptionalContent GetOrCreate(PdfDocument document)
    {
        lock (document.Objects.Gate)
        {
            if (document.State.OptionalContent is { } existing)
            {
                return existing;
            }

            var created = new PdfOptionalContent(document.Objects);
            created.StartAt(document.State.LayerVersionFloor);
            Volatile.Write(ref document.State.OptionalContent, created);
            return created;
        }
    }

    /// <summary>
    /// Drops the layer set after an edit unless the edit left every layer object alone, so a reader's choice of shown layers
    /// survives edits to pages, metadata and the like.
    /// </summary>
    /// <param name="document">The document.</param>
    internal static void RefreshOptionalContent(PdfDocument document)
    {
        lock (document.Objects.Gate)
        {
            if (document.State.OptionalContent is not { } current)
            {
                return;
            }

            if (current.IsCurrent())
            {
                current.InvalidatePages();
                return;
            }

            // A replacement must not reuse the version of a rendering made with the old set.
            document.State.LayerVersionFloor = current.Version + 1;
            Volatile.Write(ref document.State.OptionalContent, null);
        }
    }
}
