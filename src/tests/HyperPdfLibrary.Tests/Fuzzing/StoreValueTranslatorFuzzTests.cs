// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that snapshot edits belong to the target store, even when its name identifiers differ.</summary>
public sealed class StoreValueTranslatorFuzzTests
{
    /// <summary>Nested arrays, dictionaries and streams are copied without sharing mutable objects or local name handles.</summary>
    [Test]
    public void CopiesEditsIntoTheTargetsNameTable() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Char['A', 'Z']).Sample(static (payload, direct, suffix) =>
        {
            var file = TestPdf.Create(1);
            using var source = StoreOpening.Open(file, null);
            using var target = StoreOpening.Open(file, null);
            _ = target.Names.Intern("TargetOnly"u8);
            var spelling = $"Source{suffix}";
            var name = source.Names.Intern(spelling);
            var copiedName = target.Names.Intern(spelling);
            var data = new PdfDictionary(source);
            data.Set(name, PdfValue.FromName(name));
            data.Set(KnownName.Type, PdfValue.FromName(KnownName.XObject));
            var streamId = StoreEditing.Add(source, PdfValue.FromStream(new(data, payload)));
            var catalog = source.Catalog.Clone();
            catalog.Set(name, PdfValue.FromArray(new(source, [PdfValue.FromReference(streamId)])));
            var root = source.Trailer.GetRaw(KnownName.Root);
            var deleted = source.Catalog.GetRaw(KnownName.Pages).AsReference();
            StoreEditing.Delete(source, deleted);
            StoreEditing.Replace(source, root.AsReference(), PdfValue.FromDictionary(catalog));
            if (direct)
            {
                source.Trailer.Set(KnownName.Root, PdfValue.FromDictionary(catalog));
            }

            new StoreValueTranslator(source, target).ReplayEdits();
            var copy = target.Trailer.GetDictionary(KnownName.Root)!;
            var stream = copy.GetArray(copiedName)!.Get(0).AsStream()!;
            return copy.Owner == target && !ReferenceEquals(copy, catalog) && stream.Dictionary.Owner == target && stream.Dictionary.GetName(copiedName) == copiedName
                && stream.Dictionary.IsName(KnownName.Type, KnownName.XObject) && stream.CopyRawData().AsSpan().SequenceEqual(payload)
                && StoreEditing.GetEditedObjects(target, out _).Any(item => item.Number == deleted.Number && item.Deleted);
        });

    /// <summary>Nested direct metadata stops at the store's nesting bound without dropping a scalar at the boundary.</summary>
    [Test]
    public void MetadataCopyHonorsTheNestingBound() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (excess, number) =>
        {
            var file = TestPdf.Create(1);
            using var source = StoreOpening.Open(file, null);
            using var target = StoreOpening.Open(file, null);
            var depth = PdfLimits.MaxNesting + (excess ? 1 : 0);
            var value = PdfValue.FromInteger(number);
            for (var index = 0; index < depth; index++)
            {
                value = PdfValue.FromArray(new(source, [value]));
            }

            source.Trailer.Set(KnownName.Info, value);
            new StoreValueTranslator(source, target).ReplayEdits();
            var copy = target.Trailer.Get(KnownName.Info);
            for (var index = 0; index < depth; index++)
            {
                copy = copy.AsArray()!.Get(0);
            }

            return copy == (excess ? PdfValue.Null : PdfValue.FromInteger(number));
        });
}
