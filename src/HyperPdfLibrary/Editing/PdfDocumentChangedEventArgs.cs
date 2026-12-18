// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Editing;

/// <summary>Describes a change to a document's objects: an edit, an undo or a redo.</summary>
/// <param name="scopes">The parts of the document the change can affect.</param>
/// <param name="record">The history record committed, undone or redone; <see langword="null"/> when the change made none.</param>
/// <param name="undone">Whether the record was undone, which is how a redo differs from an undo.</param>
[DebuggerDisplay("PdfDocumentChangedEventArgs: {Scopes}, undone {Undone}")]
public sealed class PdfDocumentChangedEventArgs(PdfCacheScopes scopes, PdfEditRecord? record, bool undone) : EventArgs
{
    /// <summary>Gets the parts of the document the change can affect, so a subscriber can drop only what it built from them.</summary>
    public PdfCacheScopes Scopes { get; } = scopes;

    /// <summary>Gets the history record committed, undone or redone; <see langword="null"/> when the change made none.</summary>
    public PdfEditRecord? Record { get; } = record;

    /// <summary>Gets a value indicating whether the record was undone, which is how a redo differs from an undo.</summary>
    public bool Undone { get; } = undone;
}
