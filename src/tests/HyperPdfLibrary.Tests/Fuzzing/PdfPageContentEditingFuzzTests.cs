// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks resource name reservations and the conditions that make a page need regeneration.</summary>
public sealed class PdfPageContentEditingFuzzTests
{
    /// <summary>The length of a name prefix which cannot fit in the stack buffer.</summary>
    private const int LongPrefix = 50;

    /// <summary>The highest number of reserved resources.</summary>
    private const int MaximumNames = 8;

    /// <summary>A fresh name skips existing, pending and generated resources in its own category but no other category.</summary>
    [Test]
    public void AllocatedNamesAvoidOnlyTheRelevantBindings() =>
        Gen.Select(Gen.Int[1, MaximumNames], Gen.Bool, Gen.Bool).Sample(static (count, longName, inherited) =>
        {
            var prefix = longName ? new string('p', LongPrefix) : "p";
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(string.Empty, $"/Pattern << /{prefix}1 << /PatternType 2 >> >>"), null);
            var source = PdfPageContentReader.Read(doc, 0);
            var page = new PdfPageContent(doc, source.Page, null, inherited ? source.Resources : null, source.BaseMatrix, [], 0);
            var names = doc.Objects.Names;
            for (var i = 1; i <= count; i++)
            {
                var name = names.Intern(string.Create(CultureInfo.InvariantCulture, $"{prefix}{i}"));
                if (int.IsEvenInteger(i))
                {
                    PdfPageContentEditing.AddResource(page, KnownName.Pattern, name, PdfValue.FromInteger(i));
                }
                else if (i != 1 || !inherited)
                {
                    page.Generated.Add(new(KnownName.Pattern, name, PdfValue.FromInteger(i), null));
                }

                PdfPageContentEditing.AddResource(page, KnownName.Font, name, default);
            }

            var next = string.Create(CultureInfo.InvariantCulture, $"{prefix}{count + 1}");
            var candidate = names.Intern(next);
            page.Generated.Add(new(KnownName.ColorSpace, candidate, default, null));
            return names.GetString(PdfPageContentEditing.AllocateName(page, KnownName.Pattern, prefix)) == next
                && names.GetString(PdfPageContentEditing.AllocateName(page, KnownName.XObject, prefix)) == $"{prefix}1";
        });

    /// <summary>A scrubbed mark, changed object, new content or pending resource suffices to make a page dirty.</summary>
    [Test]
    public void DirtyStateTracksTheKindOfEdit() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (named, value) =>
        {
            var content = named ? "/P << /MCID 0 >> BDC 0 0 1 1 re f EMC" : "/P BMC 0 0 1 1 re f EMC";
            using var document = PdfDocumentReader.Open(PageObjectSamples.Page(content), null);
            var state = PdfPageContentReader.Read(document, 0);
            var item = state.Objects.Single();
            var mark = state.Begins.Single();
            if (PdfPageContentEditing.IsModified(state) || mark.MarkedContentId != (named ? 0 : PdfMark.NoMarkedContentId))
            {
                return false;
            }

            if (value == 0)
            {
                PdfPageContentEditing.Append(state, "q Q"u8);
            }
            else if (value == 1)
            {
                PdfPageContentEditing.Prepend(state, "q Q"u8);
            }
            else if (named)
            {
                mark.Scrub();
            }
            else
            {
                item.Delete();
            }

            return PdfPageContentEditing.IsModified(state);
        });
}
