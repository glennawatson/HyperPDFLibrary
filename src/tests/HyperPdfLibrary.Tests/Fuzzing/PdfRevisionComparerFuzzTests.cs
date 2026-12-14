// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks definition identity and comparison-local ownership without serializing an entire document.</summary>
public sealed class PdfRevisionComparerFuzzTests
{
    /// <summary>Free entries, unchanged definitions and newly appended objects are compared against their own revision.</summary>
    [Test]
    public void NewAndFreedObjectsKeepTheirRevisionValues() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, remove) =>
        {
            var bytes = MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>", "0");
            using var before = StoreOpening.Open(bytes, null);
            using var editing = StoreOpening.Open(bytes, null);
            const int target = 3;
            var old = new PdfObjectId(target, 0);
            var added = StoreEditing.Add(editing, PdfValue.FromInteger(value));
            if (remove)
            {
                StoreEditing.Delete(editing, old);
            }
            else
            {
                StoreEditing.Replace(editing, old, PdfValue.FromInteger(value + 1));
            }

            using var after = StoreOpening.Open(PdfIncrementalWriter.Save(editing), null);
            var state = new PdfRevisionComparison(after, before, new(after.Names, before.Names), 1, -1, -1, null, CancellationToken.None);
            var changes = PdfRevisionComparer.Compare(after, before, bytes.Length);
            var unchanged = PdfRevisionComparer.Compare(before, before, bytes.Length);

            // A document's store carries the context of its open, which gives the comparison its cancellation token.
            using var document = PdfDocumentReader.Open(bytes, null);
            before.Context = null;
            var contexts = PdfRevisionComparer.Compare(document.Objects, before, bytes.Length).Length + PdfRevisionComparer.Compare(before, before, bytes.Length).Length;
            return contexts == 0 && unchanged.Length == 0 && changes.Select(static entry => entry.ObjectNumber).SequenceEqual([target, added.Number])
                && PdfRevisionComparer.TryGetCandidate(state, target, bytes.Length, out var current, out var original) && original.AsInteger() == 0
                && (remove ? current.IsNull : current.AsInteger() == value + 1)
                && PdfRevisionComparer.TryGetCandidate(state, added.Number, bytes.Length, out var fresh, out var absent) && fresh.AsInteger() == value && absent.IsNull;
        });

    /// <summary>Compressed definitions need matching containers and member indexes, unlike direct objects at one file offset.</summary>
    [Test]
    public void DefinitionIdentityIncludesCompressedMemberIndex() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (offset, move, reindex) =>
        {
            using var current = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            using var signed = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var state = new PdfRevisionComparison(current, signed, new(current.Names, signed.Names), -1, -1, -1, null, CancellationToken.None);
            current.XrefState.Set(1, XrefEntryType.InFile, offset, 0);
            signed.XrefState.Set(1, XrefEntryType.InFile, offset, 1);
            var direct = Same(offset, offset) && !Same(offset, offset + 1) && Same(-1, -1);
            signed.XrefState.Set(1, XrefEntryType.Compressed, 1, 1);
            var differentKind = !Same(offset, offset);
            current.XrefState.Set(1, XrefEntryType.Compressed, move ? 0 : 1, reindex ? 0 : 1);
            return direct && differentKind && Same(offset, offset) == (!move && !reindex);

            bool Same(long left, long right) => PdfRevisionComparer.SameDefinition(state, 1, left, right);
        });

    /// <summary>Objects without a known role acquire their owner's kind only when reachable from one of its resources.</summary>
    [Test]
    public void DeferredObjectsInheritTheirOwnerAfterTheWalk() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (number, resource, acroForm) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { NextNumberState = 1 };
            var owner = new PdfObjectChange(1, PdfModificationKinds.FormFill, "owner", false);
            var state = new PdfRevisionComparison(store, store, new(store.Names, store.Names), -1, -1, acroForm ? owner.ObjectNumber : -1, null, CancellationToken.None);
            var dictionary = new PdfDictionary(store);
            var objectId = StoreEditing.Add(store, PdfValue.FromInteger(number));
            if (resource)
            {
                dictionary.Set(acroForm ? KnownName.DR : KnownName.AP, PdfValue.FromArray(new(store, [PdfValue.FromReference(objectId)])));
            }

            List<int>? pending = null;
            List<PdfObjectChange>? changes = null;
            PdfRevisionComparer.Defer(store, ref pending, objectId.Number + 1);
            PdfRevisionComparer.Defer(store, ref pending, objectId.Number);
            PdfRevisionOwnership.OwnParts(ref state, owner, PdfValue.FromInteger(number));
            PdfRevisionOwnership.OwnParts(ref state, owner, PdfValue.FromDictionary(dictionary));
            PdfRevisionComparer.CompleteUnresolved(state, pending, ref changes);
            var snapshot = PdfRevisionComparer.SnapshotChanges(changes);
            PdfRevisionComparer.ReleaseDeferred(store, pending);
            PdfRevisionComparer.ReleaseChanges(store, changes);
            return snapshot[0].ObjectNumber == objectId.Number && snapshot[0].Kind == (resource ? owner.Kind : PdfModificationKinds.Other)
                && snapshot[1].ObjectNumber == objectId.Number + 1 && snapshot[1].Kind == PdfModificationKinds.Other
                && pending!.Count == 0 && changes!.Count == 0;
        });
}
