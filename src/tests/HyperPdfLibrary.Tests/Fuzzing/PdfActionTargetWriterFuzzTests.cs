// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that actions and destinations replace each other only after a new target is valid.</summary>
public sealed class PdfActionTargetWriterFuzzTests
{
    /// <summary>Changes of kind remove the obsolete entry and keep exactly the requested action or destination.</summary>
    [Test]
    public void ChangingKindRemovesOnlyThePreviousTarget() =>
        Gen.Select(Gen.OneOf("LastPage", "FirstPage", "NextPage", "PrevPage"), Gen.Bool, Gen.Byte).Sample(static (command, owned, suffix) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var entry = new PdfDictionary(owned ? doc.Objects : null);
            var name = string.Create(CultureInfo.InvariantCulture, $"位置{suffix}");
            PdfActionTargetWriter.Apply(doc, entry, PdfBookmarkTarget.ToNamedDestination(name));
            if (entry.GetText(KnownName.Dest) != name)
            {
                return false;
            }

            PdfActionTargetWriter.Apply(doc, entry, PdfBookmarkTarget.ToNamedAction(command));
            var action = entry.GetDictionary(KnownName.A)!;
            if (entry.ContainsKey(KnownName.Dest) || !action.IsName(KnownName.S, KnownName.Named) || action.GetName(KnownName.N) != doc.Objects.Names.Intern(command))
            {
                return false;
            }

            PdfActionTargetWriter.Apply(doc, entry, PdfBookmarkTarget.ToPage(PdfExplicitDestination.FitPage(0)));
            if (entry.ContainsKey(KnownName.A) || entry.GetArray(KnownName.Dest)!.GetName(1) != KnownName.Fit)
            {
                return false;
            }

            var uri = string.Create(CultureInfo.InvariantCulture, $"https://example.test/{suffix}");
            PdfActionTargetWriter.Apply(doc, entry, PdfBookmarkTarget.ToUri(uri));
            if (entry.GetDictionary(KnownName.A)!.GetText(KnownName.URI) != uri || entry.ContainsKey(KnownName.Dest))
            {
                return false;
            }

            PdfActionTargetWriter.Apply(doc, entry, PdfBookmarkTarget.Nowhere);
            return entry.Count == 0;
        });

    /// <summary>Invalid replacements preserve both the original entry and its object identity.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task InvalidTargetsDoNotClearTheOldTarget() =>
        Gen.Select(Gen.Bool, Gen.Byte).SampleAsync(static async (empty, old) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var item = new PdfDictionary(doc.Objects);
            item.Set(KnownName.Dest, PdfValue.FromInteger(old));
            var missing = new PdfBookmarkTarget(PdfBookmarkTargetKind.Page, null, null);
            var unnamed = new PdfBookmarkTarget(PdfBookmarkTargetKind.NamedDestination, null, empty ? string.Empty : null);
            foreach (var bad in new[] { missing, PdfBookmarkTarget.ToUri("日"), PdfBookmarkTarget.ToNamedAction("Unknown"), unnamed })
            {
                await Assert.That(() => PdfActionTargetWriter.Apply(doc, item, bad)).Throws<ArgumentException>();
                await Assert.That(item.GetRaw(KnownName.Dest)).IsEqualTo(PdfValue.FromInteger(old));
            }

            await Assert.That(() => PdfActionTargetWriter.Apply(doc, item, missing with { Kind = (PdfBookmarkTargetKind)(-1) })).Throws<InvalidOperationException>();
            await Assert.That(item.Count).IsEqualTo(1);
        });
}
