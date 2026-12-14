// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares the history stacks and live trailer to a model after each operation.</summary>
public sealed class PdfEditHistoryFuzzTests
{
    /// <summary>The largest retained history in the small model.</summary>
    private const int DepthLimit = 4;

    /// <summary>The number of generated operations in each history.</summary>
    private const int Steps = 32;

    /// <summary>Committing, rolling back, undoing and redoing preserve the value and stack ordering.</summary>
    [Test]
    public void EachOperationMatchesTwoModelStacks() =>
        Gen.Select(Gen.Byte.Array[Steps], Gen.Int[0, DepthLimit]).Sample(static (operations, depth) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var history = PdfDocumentEditing.GetHistory(doc);
            history.Depth = depth;
            var key = doc.Objects.Names.Intern("HistoryTest"u8);
            var model = new HistoryModel();
            foreach (var op in operations)
            {
                if (!Step(doc, model, key, op) || !model.Matches(history) || doc.Objects.Trailer.Get(key).AsInt32() != model.Value)
                {
                    return false;
                }
            }

            history.Clear();
            return history.Depth == depth && history.NextUndo is null && history.NextRedo is null && history.UndoLabel is null && history.RedoLabel is null;
        });

    /// <summary>Undo and redo cannot escape an open transaction, and reducing depth drops the least recent record.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task OpenTransactionsKeepTheirChangesUntilTheyEnd() =>
        Gen.Bool.SampleAsync(static async undoFirst =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var history = PdfDocumentEditing.GetHistory(doc);
            var key = doc.Objects.Names.Intern("EditTest"u8);
            for (var i = 0; i < DepthLimit; i++)
            {
                using var tx = PdfDocumentEditing.BeginEdit(doc, i.ToString(CultureInfo.InvariantCulture));
                tx.SetTrailerEntry(key, PdfValue.FromInteger(i + 1));
                tx.Commit();
            }

            if (undoFirst)
            {
                for (var i = 0; i < DepthLimit; i++)
                {
                    await Assert.That(history.Undo()).IsTrue();
                }
            }

            history.Depth = 1;
            await Assert.That(history.UndoCount + history.RedoCount).IsEqualTo(1);
            await Assert.That(() => history.Depth = -1).Throws<ArgumentOutOfRangeException>();
            using var held = PdfDocumentEditing.BeginEdit(doc, "pending", PdfCacheScopes.None);
            await Assert.That(() => history.Undo()).Throws<InvalidOperationException>();
            await Assert.That(() => history.Redo()).Throws<InvalidOperationException>();
            held.Rollback();
        });

    /// <summary>Applies one byte-selected operation to the document and the model.</summary>
    /// <param name="doc">The document under test.</param>
    /// <param name="model">Independent expected state.</param>
    /// <param name="key">The trailer entry changed by each edit.</param>
    /// <param name="op">The operation and proposed value.</param>
    /// <returns>Whether undo or redo reported the expected result.</returns>
    private static bool Step(PdfDocument doc, HistoryModel model, PdfName key, byte op)
    {
        var history = PdfDocumentEditing.GetHistory(doc);
        switch (op % DepthLimit)
        {
            case 0:
            {
                return history.Undo() == model.StepHistory(true);
            }

            case 1:
            {
                return history.Redo() == model.StepHistory(false);
            }

            default:
            {
                var label = op.ToString(CultureInfo.InvariantCulture);
                using var tx = PdfDocumentEditing.BeginEdit(doc, label, PdfCacheScopes.None);
                tx.SetTrailerEntry(key, PdfValue.FromInteger(0));
                tx.SetTrailerEntry(key, PdfValue.FromInteger(op));
                tx.AddKinds(PdfChangeKinds.Metadata);
                if ((op & 1) != 0)
                {
                    tx.Commit();
                    model.Commit(op, label, history.Depth);
                }

                return true;
            }
        }
    }

    /// <summary>The expected history and current value.</summary>
    private sealed class HistoryModel
    {
        /// <summary>Applied changes in commit order.</summary>
        private readonly List<Change> _undo = [];

        /// <summary>Changes returned by undo, latest first when read from the end.</summary>
        private readonly List<Change> _redo = [];

        /// <summary>Gets the expected value in the trailer.</summary>
        internal int Value { get; private set; }

        /// <summary>Records the value and drops any unavailable undo or redo entries.</summary>
        /// <param name="value">The new value.</param>
        /// <param name="label">The display name.</param>
        /// <param name="depth">The maximum number of undo entries.</param>
        internal void Commit(int value, string label, int depth)
        {
            _undo.Add(new(Value, value, label));
            Value = value;
            _redo.Clear();
            if (_undo.Count > depth)
            {
                _undo.RemoveAt(0);
            }
        }

        /// <summary>Returns whether a change was available and takes that step.</summary>
        /// <param name="undo">Whether to restore the earlier value.</param>
        /// <returns>Whether the source stack was nonempty.</returns>
        internal bool StepHistory(bool undo)
        {
            var from = undo ? _undo : _redo;
            if (from.Count == 0)
            {
                return false;
            }

            var entry = from[^1];
            from.RemoveAt(from.Count - 1);
            (undo ? _redo : _undo).Add(entry);
            Value = undo ? entry.Before : entry.After;
            return true;
        }

        /// <summary>Compares the visible history without mutating it.</summary>
        /// <param name="history">The history to compare.</param>
        /// <returns>Whether the counts, records and labels agree.</returns>
        internal bool Matches(PdfEditHistory history) =>
            history.UndoCount == _undo.Count && history.RedoCount == _redo.Count
            && history.UndoLabel == _undo.LastOrDefault()?.Label && history.RedoLabel == _redo.LastOrDefault()?.Label
            && MatchesRecord(history.NextUndo, history.UndoLabel) && MatchesRecord(history.NextRedo, history.RedoLabel);

        /// <summary>Checks the kind, cache scope and label of the record exposed for a stack.</summary>
        /// <param name="record">The top record if any.</param>
        /// <param name="label">The stack's top label.</param>
        /// <returns>Whether the record agrees with the model's edit.</returns>
        private static bool MatchesRecord(PdfEditRecord? record, string? label) =>
            record is null ? label is null : record.Label == label && record.Kinds == PdfChangeKinds.Metadata && record.Scopes == PdfCacheScopes.None;
    }

    /// <summary>Independent before and after values for one committed edit.</summary>
    /// <param name="Before">The preceding trailer value.</param>
    /// <param name="After">The new trailer value.</param>
    /// <param name="Label">The transaction's display name.</param>
    private sealed record Change(int Before, int After, string Label);
}
