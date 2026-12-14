// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks copied navigation actions, including repeated names, missing pages and branching action chains.</summary>
public sealed class PdfCarryDestinationsFuzzTests
{
    /// <summary>The real page object in both fixtures.</summary>
    private const int PageNumber = 3;

    /// <summary>More actions than a single chain can carry.</summary>
    private const int LongChain = 300;

    /// <summary>Repeated references to an empty named destination still resolve; colliding names stay distinct from existing target names.</summary>
    [Test]
    public void EmptyAndCollidingNamesRetainTheirDestination() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (clash, wrapper) =>
        {
            const string page = "[3 0 R /Fit]";
            using var source = StructureDocuments.Open($"/Names << /Dests << /Names [() {page}] >> >> /Dests << /a {(wrapper ? "<< /D [3 0 R /Fit] >>" : page)} >>");
            using var target = StructureDocuments.Open(clash ? "/Dests << /a [3 0 R /Fit] >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Carry destinations");
            var context = new PdfCarryContext(new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token));
            context.AddPage(new(PageNumber, 0), new(PageNumber, 0));
            var carry = new PdfCarryDestinations(context);
            var empty = PdfValue.FromString([]);
            var named = PdfValue.FromName(source.Objects.Names.Intern("a"));
            var absent = PdfValue.FromString("unknown"u8.ToArray());
            var first = carry.Rewrite(empty);
            var second = carry.Rewrite(empty);
            var old = carry.Rewrite(named);
            var again = carry.Rewrite(named);
            if (first.Kind != PdfKind.String || second.Kind != PdfKind.String || !second.AsStringBytes().IsEmpty || !carry.Rewrite(absent).IsNull || !carry.Rewrite(absent).IsNull)
            {
                return false;
            }

            carry.Finish();
            context.Flush();
            edit.Commit();
            var destinations = target.Catalog.GetDictionary(KnownName.Names)!.GetDictionary(KnownName.Dests);
            var resolved = NameTree.Find(destinations, old.AsStringBytes());
            return old.AsStringBytes().SequenceEqual(clash ? "a_1"u8 : "a"u8) && old.AsStringBytes().SequenceEqual(again.AsStringBytes())
                && (resolved.AsDictionary()?.GetArray(KnownName.D) ?? resolved.AsArray())!.GetRaw(0).AsReference().Number == PageNumber
                && NameTree.Find(destinations, []).AsArray()!.GetRaw(0).AsReference().Number == PageNumber;
        });

    /// <summary>Nested go-to actions retain only copied pages; unrelated actions and additional triggers retain their original values.</summary>
    [Test]
    public void RewrittenChainsDoNotPointOutsideTheCopy() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (live, array, unchanged) =>
        {
            var dest = live ? "[3 0 R /Fit]" : "[0 /Fit]";
            const string harmless = "<< /S /Named /N /NextPage >>";
            var go = $"<< /S /GoTo /D {dest} >>";
            var entries = unchanged ? harmless : go;
            var next = array ? $"[{entries}]" : entries;
            using var source = StructureDocuments.Open(string.Empty, $"<< /Dest 1 /A << /S /Named /Next {next} >> /AA << /E {go} /X {harmless} >> >>");
            using var target = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Carry actions");
            var context = new PdfCarryContext(new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token));
            context.AddPage(new(PageNumber, 0), new(PageNumber, 0));
            var carry = new PdfCarryDestinations(context);
            var holder = StructureDocuments.Dictionary(source, PageNumber + 1).Clone();
            var touched = carry.Fix(holder);
            var additional = holder.GetDictionary(KnownName.AA)!;
            var rewritten = holder.GetDictionary(KnownName.A)!.Get(KnownName.Next);
            holder.Set(KnownName.AA, PdfValue.FromInteger(1));
            return touched && holder.GetRaw(KnownName.Dest).IsNull && rewritten.IsNull == !(live || unchanged)
                && additional.ContainsKey(KnownName.E) == live && additional.Has("X")
                && carry.Fix(holder) && holder.GetInt32(KnownName.AA) == 1 && !carry.Fix(new(source.Objects));
        });

    /// <summary>A long branching or circular action chain stops within its budget without losing the first action.</summary>
    [Test]
    public void LongChainsStopAtAnActionBoundary() =>
        Gen.Bool.Sample(static array =>
        {
            using var source = StructureDocuments.Open(string.Empty, "<< /S /Named /Next 4 0 R >>");
            using var target = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Bound actions");
            var carry = new PdfCarryDestinations(new(new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token)));
            var action = StructureDocuments.Dictionary(source, PageNumber + 1).Clone();
            if (array)
            {
                action.Set(KnownName.Next, PdfValue.FromArray(new(source.Objects, Enumerable.Repeat(PdfValue.FromInteger(1), LongChain).ToArray())));
            }

            var result = carry.RewriteAction(PdfValue.FromDictionary(action)).AsDictionary()!;
            if (array)
            {
                return result.GetArray(KnownName.Next)!.Count is > 0 and < LongChain;
            }

            var count = 1;
            while (result.GetDictionary(KnownName.Next) is { } child && count < LongChain)
            {
                result = child;
                count++;
            }

            return count is > 1 and < LongChain && !result.ContainsKey(KnownName.Next);
        });
}
