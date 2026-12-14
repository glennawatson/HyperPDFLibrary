// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Editing;

/// <summary>
/// A committed edit in a document's undo history. Each record is its own identity, so a caller can keep its own facts about
/// an edit, such as the page sizes on either side of it, in a <see cref="System.Runtime.CompilerServices.ConditionalWeakTable{TKey, TValue}"/>.
/// </summary>
[DebuggerDisplay("PdfEditRecord: {Label}")]
public sealed class PdfEditRecord
{
    /// <summary>Initializes a new instance of the <see cref="PdfEditRecord"/> class.</summary>
    /// <param name="label">The transaction's description.</param>
    /// <param name="kinds">The kinds of change the transaction declared.</param>
    /// <param name="scopes">The parts of the document the transaction's changes can affect.</param>
    /// <param name="before">The objects before the transaction, in the order first touched.</param>
    /// <param name="after">The same objects after it.</param>
    /// <param name="trailerBefore">The trailer entries before the transaction.</param>
    /// <param name="trailerAfter">The same entries after it.</param>
    internal PdfEditRecord(
        string label,
        PdfChangeKinds kinds,
        PdfCacheScopes scopes,
        PdfObjectState[] before,
        PdfObjectState[] after,
        PdfTrailerEntry[] trailerBefore,
        PdfTrailerEntry[] trailerAfter)
    {
        Label = label;
        Kinds = kinds;
        Scopes = scopes;
        Before = before;
        After = after;
        TrailerBefore = trailerBefore;
        TrailerAfter = trailerAfter;
    }

    /// <summary>Gets the edit's description, shown for undo.</summary>
    public string Label { get; }

    /// <summary>Gets the kinds of change the edit declared.</summary>
    public PdfChangeKinds Kinds { get; }

    /// <summary>Gets the parts of the document the edit's changes can affect.</summary>
    public PdfCacheScopes Scopes { get; }

    /// <summary>Gets the objects before the edit, in the order first touched.</summary>
    internal PdfObjectState[] Before { get; }

    /// <summary>Gets the same objects after the edit.</summary>
    internal PdfObjectState[] After { get; }

    /// <summary>Gets the trailer entries before the edit.</summary>
    internal PdfTrailerEntry[] TrailerBefore { get; }

    /// <summary>Gets the same trailer entries after the edit.</summary>
    internal PdfTrailerEntry[] TrailerAfter { get; }
}
