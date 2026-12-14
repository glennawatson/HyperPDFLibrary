// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that trapping repairs preserve the other annotations and never retain stale traps.</summary>
public sealed class PdfTrapNetworkValidatorFuzzTests
{
    /// <summary>The smallest number of generated layouts.</summary>
    private const int Samples = 64;

    /// <summary>Original states are empty when an edited page's old object or annotation array did not exist.</summary>
    [Test]
    public void NewAnnotationStatesDoNotAssumeAPreviousArray() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (directPage, formerDictionary) =>
        {
            using var doc = StructureDocuments.Open(string.Empty, formerDictionary ? "<< >>" : "1");
            var store = doc.Objects;
            var network = new PdfDictionary(store);
            network.Set(KnownName.Subtype, PdfValue.FromName(KnownName.TrapNet));
            network.Set(KnownName.LastModified, PdfValue.FromString("D:2019"u8.ToArray()));
            var annotation = new PdfDictionary(store);
            annotation.Set(KnownName.AS, PdfValue.FromName(KnownName.Form));
            var entries = new PdfArray(store);
            entries.Add(PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromDictionary(annotation))));
            entries.Add(PdfValue.FromDictionary(network));
            var dictionary = new PdfDictionary(store);
            var array = PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromArray(entries)));
            dictionary.Set(KnownName.Annots, array);
            const int originalNumber = 4;
            var id = new PdfObjectId(originalNumber, 0);
            StoreEditing.Replace(store, id, PdfValue.FromDictionary(dictionary));
            var page = new PdfTrapNetworkPage(store, 0, directPage ? default : id, dictionary, entries, 1, 1);
            var check = PdfTrapNetworkValidator.Check(page, new(store));
            return check.Touched && (check.Problems & PdfTrapNetworkProblems.AnnotationsChanged) != 0;
        });

    /// <summary>Checking a file that has not been edited separates bad appearance and tracking entries from edits.</summary>
    [Test]
    public void UneditedNetworksDistinguishMalformedEntries() =>
        Gen.Bool.Sample(static first =>
        {
            return Check(string.Empty, TrapNetworkPdf.Tracking, PdfTrapNetworkProblems.MissingAppearance)
                && Check("/AP << /N << /Off 11 0 R >> >> /AS /On", TrapNetworkPdf.Tracking, PdfTrapNetworkProblems.MissingAppearance)
                && Check("/AP << /N << /On 11 0 R >> >>", TrapNetworkPdf.Tracking, PdfTrapNetworkProblems.MissingAppearance)
                && Check("/AP << /N 11 0 R >> /AS /On", TrapNetworkPdf.Tracking, PdfTrapNetworkProblems.None)
                && Check(TrapNetworkPdf.Appearance, "/LastModified (D:2018)", PdfTrapNetworkProblems.PageNewer)
                && Check(TrapNetworkPdf.Appearance, "/Version [4 0 R] /AnnotStates [null /On null]", PdfTrapNetworkProblems.AnnotationsChanged)
                && Check(TrapNetworkPdf.Appearance, "/Version [1 0 R] /AnnotStates [null 1]", PdfTrapNetworkProblems.AnnotationsChanged);

            bool Check(string appearance, string tracking, PdfTrapNetworkProblems expected)
            {
                var sample = new TrapNetworkSample($"/F 68 {appearance} {tracking}", "/LastModified (D:2019)", first, false);
                using var doc = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
                using var budget = FuzzInputs.Budget();
                var page = PdfTrapNetworkPages.Find(doc.Objects, budget.Token)!.Single();
                var check = PdfTrapNetworkValidator.Check(page, new(doc.Objects));
                var problems = check.Problems & ~PdfTrapNetworkProblems.NotLast;
                return !check.Touched && (expected == PdfTrapNetworkProblems.None ? problems == expected : (expected & problems) == expected);
            }
        });

    /// <summary>A new page has no old content to invalidate; replacing the content or resources of an existing page does.</summary>
    [Test]
    public void PageReplacementsUseOriginalObjectIdentity() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (resources, dated) =>
        {
            var sample = dated ? TrapNetworkPdf.Dated(string.Empty) : TrapNetworkPdf.Versioned;
            using var doc = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
            var store = doc.Objects;
            using var budget = FuzzInputs.Budget();
            var page = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
            var copyId = StoreEditing.Add(store, PdfValue.FromDictionary(page.Page.Clone()));
            var added = PdfTrapNetworkValidator.Check(page with { Id = copyId }, new(store));
            var old = page.Page.Clone();
            _ = old.Remove(resources ? KnownName.Resources : KnownName.Contents);
            StoreEditing.Replace(store, page.Id, PdfValue.FromDictionary(old));
            var changed = PdfTrapNetworkValidator.Check(page with { Page = old }, new(store));
            var edits = new PdfTrapNetworkEdits(store);
            return added.Touched && !added.MustRemove && edits.Differs(copyId.Number) && !edits.Changed(copyId.Number)
                && changed.Touched && (changed.Problems & PdfTrapNetworkProblems.ContentChanged) != 0;
        });

    /// <summary>A changed extra version entry counts as touched even when the page does not draw it.</summary>
    [Test]
    public void ExtraVersionEntriesAndIndirectContainersAreTracked() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (container, value) =>
        {
            const string version = "/Version [4 0 R 5 0 R 6 0 R 7 0 R 15 0 R] /AnnotStates [null /On]";
            var sample = new TrapNetworkSample($"{TrapNetworkPdf.Appearance} {version}", string.Empty, false, false);
            using var doc = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
            var store = doc.Objects;
            using var budget = FuzzInputs.Budget();
            var page = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
            var id = new PdfObjectId(TrapNetworkPdf.SecondContentObject, 0);
            StoreEditing.Replace(store, id, PdfValue.FromInteger(value));
            if (container)
            {
                var contents = new PdfArray(store);
                contents.Add(page.Page.GetRaw(KnownName.Contents));
                var arrayId = StoreEditing.Add(store, PdfValue.FromArray(contents));
                var copy = page.Page.Clone();
                copy.Set(KnownName.Contents, PdfValue.FromReference(arrayId));
                page = page with { Page = copy };
            }

            var result = PdfTrapNetworkValidator.Check(page, new(store));
            return result.Touched && (result.Problems & PdfTrapNetworkProblems.ContentChanged) != 0;
        });

    /// <summary>Matching dates or version entries keep a unique network; duplicates and unverifiable entries remove it.</summary>
    [Test]
    public void RepairsOrRemovesExactlyTheNetworks() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (first, wrongFlags, direct) =>
            {
                var appearance = wrongFlags ? "/F 1 /AP << /N 11 0 R >>" : TrapNetworkPdf.Appearance;
                return Check(TrapNetworkPdf.Tracking, false, false) && Check("/LastModified (D:2020)", false, false)
                    && Check("/LastModified (no date)", false, true) && Check("/Version []", false, true)
                    && Check("/LastModified (D:2020) /Version []", false, true) && Check("/LastModified (D:2020) /AnnotStates []", false, true)
                    && Check(TrapNetworkPdf.Tracking, true, true) && Check("/Version [] /AnnotStates []", false, true);

                bool Check(string tracking, bool duplicate, bool remove)
                {
                    var sample = new TrapNetworkSample($"{appearance} {tracking}", string.Empty, first && !duplicate, duplicate);
                    using var document = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
                    var store = document.Objects;
                    using var budget = FuzzInputs.Budget();
                    var page = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
                    var entries = page.Annotations.Clone();
                    if (direct)
                    {
                        entries.SetAt(page.NetworkIndex, PdfValue.FromDictionary(page.Network));
                    }

                    entries.Insert(0, PdfValue.FromInteger(0));
                    var changed = page.Page.Clone();
                    changed.Set(KnownName.Annots, PdfValue.FromArray(entries));
                    StoreEditing.Replace(store, page.Id, PdfValue.FromDictionary(changed));
                    page = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
                    var state = PdfTrapNetworkValidator.Check(page, new(store));
                    var others = PdfTrapNetworkReader.Without(store, entries).Items.ToArray();
                    if (state.MustRemove != remove || !state.Touched)
                    {
                        return false;
                    }

                    using var edit = PdfDocumentEditing.BeginEdit(document, "Check traps");
                    var action = PdfTrapNetworkFix.Apply(edit, page, state);
                    edit.Commit();
                    var current = StoreReading.GetDictionary(store, page.Id)!.GetArray(KnownName.Annots)!;
                    if (remove)
                    {
                        return action == PdfTrapNetworkAction.Removed && current.Items.SequenceEqual(others);
                    }

                    var kept = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
                    return action == PdfTrapNetworkAction.Repaired && kept.NetworkIndex == others.Length
                        && current.Items[..others.Length].SequenceEqual(others) && PdfTrapNetworkValidator.Check(kept, new(store)).Problems == PdfTrapNetworkProblems.None;
                }
            },
            iter: Samples);

    /// <summary>Changing a required object or an annotation state invalidates the same traps under either tracking method.</summary>
    [Test]
    public void EditsToTrackedObjectsInvalidateTheNetwork() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (dated, changeState, value) =>
            {
                var sample = dated ? TrapNetworkPdf.Dated("D:2019") : TrapNetworkPdf.Versioned;
                using var document = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
                var store = document.Objects;
                var number = changeState ? TrapNetworkPdf.SquareObject : TrapNetworkPdf.GraphicsStateObject;
                var id = new PdfObjectId(number, 0);
                var changed = StoreReading.GetDictionary(store, id)!.Clone();
                changed.Set(KnownName.AS, PdfValue.FromName(store.Names.Intern("On"u8)));
                changed.Set(KnownName.F, PdfValue.FromInteger(value));
                StoreEditing.Replace(store, id, PdfValue.FromDictionary(changed));
                using var budget = FuzzInputs.Budget();
                var page = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
                var result = PdfTrapNetworkValidator.Check(page, new(store));
                var expected = changeState ? PdfTrapNetworkProblems.AnnotationsChanged : PdfTrapNetworkProblems.ContentChanged;
                return result.MustRemove && result.Touched && (result.Problems & expected) != 0;
            },
            iter: Samples);
}
