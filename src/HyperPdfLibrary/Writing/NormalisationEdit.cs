// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Writing;

/// <summary>
/// The undoable edit a content normalisation makes. It joins the transaction already open on the document, or starts one
/// when the first page needs a change, so a document that needs none records nothing.
/// </summary>
internal sealed class NormalisationEdit
{
    /// <summary>The undo label of the edit.</summary>
    private const string Label = "Normalise page content";

    /// <summary>The objects the edit changes.</summary>
    private readonly PdfObjectStore _store;

    /// <summary>The transaction, started on first use.</summary>
    private PdfEditTransaction? _transaction;

    /// <summary>The transaction this edit must finish, or null when the caller owns it.</summary>
    private PdfEditTransaction? _owned;

    /// <summary>Initializes a new instance of the <see cref="NormalisationEdit"/> class.</summary>
    /// <param name="store">The objects the edit changes.</param>
    internal NormalisationEdit(PdfObjectStore store) => _store = store;

    /// <summary>Gets or sets the number of pages changed.</summary>
    internal int Pages { get; set; }

    /// <summary>Gets the transaction, starting or joining one on first use.</summary>
    internal PdfEditTransaction Transaction => _transaction ??= JoinOrBegin();

    /// <summary>Commits the transaction when this edit started it.</summary>
    internal void Commit()
    {
        if (Pages > 0)
        {
            Transaction.AddKinds(PdfChangeKinds.PageChanges);
        }

        _owned?.Commit();
    }

    /// <summary>Rolls the transaction back when this edit started it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Rollback() => _owned?.Rollback();

    /// <summary>Joins the open transaction, or starts one.</summary>
    /// <returns>The transaction.</returns>
    private PdfEditTransaction JoinOrBegin()
    {
        var transaction = PdfGuardTransactions.JoinOrBegin(_store, Label, out var owned);
        _owned = owned ? transaction : null;
        return transaction;
    }
}
