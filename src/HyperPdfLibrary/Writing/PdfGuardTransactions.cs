// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Writing;

/// <summary>Opens the transaction that a save-time guard makes its changes in.</summary>
internal static class PdfGuardTransactions
{
    /// <summary>Writes one save-time replacement, leaving an existing transaction for its caller to finish.</summary>
    /// <param name="store">The objects being written.</param>
    /// <param name="label">The undo label when no transaction is open.</param>
    /// <param name="id">The object being changed.</param>
    /// <param name="value">The replacement.</param>
    internal static void Replace(PdfObjectStore store, string label, PdfObjectId id, PdfValue value)
    {
        var transaction = JoinOrBegin(store, label, out var ownsTransaction);
        using var owned = ownsTransaction ? transaction : null;
        transaction.Replace(id, value);
        owned?.Commit();
    }

    /// <summary>Joins the open transaction, or starts one the caller commits.</summary>
    /// <param name="store">The objects being written.</param>
    /// <param name="label">The undo label of a new transaction.</param>
    /// <param name="owned">Whether a new transaction was started.</param>
    /// <returns>The transaction.</returns>
    internal static PdfEditTransaction JoinOrBegin(PdfObjectStore store, string label, out bool owned)
    {
        lock (store.Gate)
        {
            if (StoreTransactions.GetCurrentTransaction(store) is { } open)
            {
                owned = false;
                return open;
            }

            owned = true;
            return StoreTransactions.BeginTransaction(store, label);
        }
    }
}
