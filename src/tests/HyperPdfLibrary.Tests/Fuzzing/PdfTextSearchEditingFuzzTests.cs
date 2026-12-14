// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a search plan changes exactly the live glyphs it describes.</summary>
public sealed class PdfTextSearchEditingFuzzTests
{
    /// <summary>The number of generated pages per property.</summary>
    private const int Samples = 64;

    /// <summary>One glyph in each of two text objects.</summary>
    private const int Two = 2;

    /// <summary>Layout gaps have no glyph to edit. A phrase spanning a line end is refused instead.</summary>
    [Test]
    public void SyntheticSeparatorsAreNotStandaloneMatches() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (lineEnd, shift) =>
            {
                var content = string.Create(CultureInfo.InvariantCulture, $"BT /F1 12 Tf 0 0 Td (A) Tj {shift + byte.MaxValue} {(lineEnd ? byte.MaxValue : 0)} Td (B) Tj ET");
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(content), null);
                using var budget = FuzzInputs.Budget();
                var page = PdfPageContentReader.Read(doc, 0, budget.Token);
                var plan = PdfTextSearchEditing.Plan(page, "a b", string.Empty, new() { IgnoreCase = true });
                var match = plan.Matches.Single();
                return PdfTextSearchEditing.Plan(page, " ", "x", null).Matches.Count == 0
                    && match.Parts.Count == Two && match.Size > 0 && match.Bounds.Width > 0
                    && match.CanApply != lineEnd && (match.Reason is null) != lineEnd
                    && match.Issue == (lineEnd ? PdfTextEditIssue.MultipleLines : PdfTextEditIssue.None)
                    && PdfTextSearchEditing.Apply(page, plan) == (lineEnd ? 0 : 1)
                    && PdfTextSearchEditing.Apply(page, plan, plan.Matches) == 0;
            },
            iter: Samples);

    /// <summary>A plan is stale if any of its glyphs has since been removed, not just the first.</summary>
    [Test]
    public void StaleMatchesPreserveEverySurvivingGlyph() =>
        Gen.Select(Gen.Bool, Gen.Byte, Gen.Bool).Sample(
            static (deleted, index, lower) =>
            {
                const string word = "ALPHABET";
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page($"BT /F1 12 Tf ({word}) Tj ET"), null);
                var page = PdfPageContentReader.Read(doc, 0);
                var item = (PdfTextObject)page.Objects.Single();
                var plan = PdfTextSearchEditing.Plan(page, lower ? word.ToLowerInvariant() : word, "q", new() { IgnoreCase = lower, Font = AppearanceFont.Helvetica, Fallback = null });
                if (deleted)
                {
                    item.Delete();
                }
                else
                {
                    _ = item.RemoveGlyph(index % word.Length);
                }

                var before = item.GetRemainingText();
                return PdfTextSearchEditing.Apply(page, plan) == 0 && before == item.GetRemainingText()
                    && PdfTextSearchEditing.Plan(page, word, "q", null).Matches.Count == 0;
            },
            iter: Samples);

    /// <summary>Only complete glyphs in editable writing directions may be replaced.</summary>
    [Test]
    public void MappedGlyphsRespectTheirBoundaries() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (rtl, tagged) =>
            {
                using var doc = PdfDocumentReader.Open(PdfTextSearchEditingTests.MappedFontPage(rtl ? "<41> <05D0>" : "<41> <00660069>", "(AA)"), null);
                var page = PdfPageContentReader.Read(doc, 0);
                var whole = PdfTextSearchEditing.Plan(page, rtl ? "א" : "fi", string.Empty, new() { AllowTaggedContent = tagged });
                if (rtl)
                {
                    return whole.Matches.Count == Two && whole.Matches.All(static m => m.Issue == PdfTextEditIssue.RightToLeft) && PdfTextSearchEditing.Apply(page, whole) == 0;
                }

                var partial = PdfTextSearchEditing.Plan(page, tagged ? "f" : "i", string.Empty, null);
                return partial.Matches.All(static m => m.Issue == PdfTextEditIssue.Ligature) && PdfTextSearchEditing.Apply(page, whole, [whole.Matches[^1]]) == 1
                    && ((PdfTextObject)page.Objects[0]).GetRemainingText() == "fi" && PdfTextSearchEditing.Apply(page, whole) == 1;
            },
            iter: Samples);

    /// <summary>A separately read page or a single foreign match invalidates the entire request before any change.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task PlansRejectForeignPagesAndMatches() =>
        Gen.Bool.SampleAsync(static async reverse =>
        {
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page("BT /F1 12 Tf (aa) Tj ET"), null);
            var page = PdfPageContentReader.Read(doc, 0);
            var plan = PdfTextSearchEditing.Plan(page, "a", string.Empty, null);
            var another = PdfTextSearchEditing.Plan(page, "a", string.Empty, null);
            var otherPage = PdfPageContentReader.Read(doc, 0);
            var local = plan.Matches[reverse ? 0 : 1];
            var foreign = another.Matches[reverse ? 1 : 0];
            await Assert.That(() => PdfTextSearchEditing.Apply(otherPage, plan)).Throws<ArgumentException>();
            await Assert.That(() => PdfTextSearchEditing.Apply(page, plan, [local, foreign])).Throws<ArgumentException>();
            await Assert.That(PdfPageContentEditing.IsModified(page)).IsFalse();
        });

    /// <summary>Each drawing of a form can be changed independently and cannot match across its boundary.</summary>
    [Test]
    public void FormSearchIsLocalToOneDrawing() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (searchForms, last) =>
            {
                const string word = "Shared";
                using var doc = PdfDocumentReader.Open(PdfTextSearchEditingTests.FormPage("/Fm1 Do /Fm1 Do"), null);
                var page = PdfPageContentReader.Read(doc, 0);
                var options = new PdfTextEditOptions { SearchForms = searchForms };
                var plan = PdfTextSearchEditing.Plan(page, word, "replacement", options);
                if (!searchForms)
                {
                    return plan.Notes.Count == 1 && plan.Matches.Count == 0;
                }

                var chosen = plan.Matches[last ? 1 : 0];
                return plan.Matches.Count == Two && chosen.Form is not null && chosen.Text == word
                    && PdfTextSearchEditing.Plan(page, "d\0\0S", string.Empty, options).Matches.Count == 0
                    && PdfTextSearchEditing.Apply(page, plan, [chosen]) == 1 && PdfTextSearchEditing.Apply(page, plan) == 1;
            },
            iter: Samples);

    /// <summary>Tagged and overflowing matches report why they cannot be applied; shrinking never enlarges text.</summary>
    [Test]
    public void FitAndTagPoliciesAreIndependent() =>
        Gen.Select(Gen.Enum<PdfTextOverflow>(), Gen.Bool, Gen.Bool).Sample(
            static (overflow, marked, allowTags) =>
            {
                const string text = "BT /F1 12 Tf (ab cd) Tj ET";
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(marked ? $"/P BMC {text} EMC" : text), null);
                var page = PdfPageContentReader.Read(doc, 0);
                var options = new PdfTextEditOptions { Overflow = overflow, AllowTaggedContent = allowTags };
                var small = PdfTextSearchEditing.Plan(page, "ab", "abc", options).Matches.Single();
                var wide = PdfTextSearchEditing.Plan(page, "ab", "WWWWWWWWWW", options).Matches.Single();
                return marked && !allowTags
                    ? small.Issue == PdfTextEditIssue.TaggedContent && wide.Issue == small.Issue
                    : wide.CanApply == (overflow == PdfTextOverflow.Allow)
                    && small.CanApply == (overflow is PdfTextOverflow.Shrink or PdfTextOverflow.Allow)
                    && (small.Size < wide.Size) == (overflow == PdfTextOverflow.Shrink)
                    && PdfTextSearchEditing.Plan(page, "ab", "i", options).Matches.Single().CanApply;
            },
            iter: Samples);
}
