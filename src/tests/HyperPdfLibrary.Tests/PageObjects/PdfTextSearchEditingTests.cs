// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Creation;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.PageObjects;

/// <summary>Checks search-driven text editing: matching across objects, dry-run plans, refusals and saved results.</summary>
public sealed class PdfTextSearchEditingTests
{
    /// <summary>The number of text objects the split phrase covers.</summary>
    private const int TwoObjects = 2;

    /// <summary>The word the plan tests look for.</summary>
    private const string WorldWord = "World";

    /// <summary>The word the plan tests write.</summary>
    private const string ThereWord = "There";

    /// <summary>New text much wider than the old.</summary>
    private const string Wide = "WWWWWWWWWW";

    /// <summary>The word the test form holds.</summary>
    private const string Shared = "Shared";

    /// <summary>The word that replaces it.</summary>
    private const string Edited = "Edited";

    /// <summary>The baseline of the form's word.</summary>
    private const int FormBaseline = 100;

    /// <summary>How far down the second drawing of the form is moved.</summary>
    private const int FormShift = 50;

    /// <summary>How close a direction must be to the expected one.</summary>
    private const float Tolerance = 0.01F;

    /// <summary>A phrase split over text-show operators and two sizes is found as one match and replaced without touching the text around it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PhraseAcrossOperatorsAndStylesIsReplaced()
    {
        var pdf = PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (Total: ) Tj /F1 14 Tf (12) Tj (34) Tj /F1 12 Tf ( due) Tj ET");
        PdfTextEditPlan? plan = null;

        var edited = PageObjectSamples.Edit(pdf, content =>
        {
            plan = PdfTextSearchEditing.Plan(content, "1234", "5678", null);
            _ = PdfTextSearchEditing.Apply(content, plan);
        });
        var text = await CreatedFiles.TextOfAsync(edited, 0);

        var match = plan!.Matches.Single();
        await Assert.That(match.CanApply).IsTrue();
        await Assert.That(match.Parts.Count).IsEqualTo(TwoObjects);
        await Assert.That(text).Contains("Total:");
        await Assert.That(text).Contains("5678");
        await Assert.That(text).Contains("due");
        await Assert.That(text).DoesNotContain("1234");
    }

    /// <summary>Making a plan changes nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PlansAreDryRuns()
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (Hello World) Tj ET"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var plan = PdfTextSearchEditing.Plan(content, WorldWord, ThereWord, null);

        await Assert.That(plan.Matches.Single().Text).IsEqualTo(WorldWord);
        await Assert.That(PdfPageContentEditing.IsModified(content)).IsFalse();
    }

    /// <summary>New text wider than the old is refused before the text after it, shrunk on request, or written over on request.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OverflowFollowsThePolicy()
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (ab cd) Tj ET"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var refused = PdfTextSearchEditing.Plan(content, "ab", Wide, null).Matches.Single();
        var shrunk = PdfTextSearchEditing.Plan(content, "ab", "abc", new() { Overflow = PdfTextOverflow.Shrink }).Matches.Single();
        var allowed = PdfTextSearchEditing.Plan(content, "ab", Wide, new() { Overflow = PdfTextOverflow.Allow }).Matches.Single();
        var atLineEnd = PdfTextSearchEditing.Plan(content, "cd", Wide, null).Matches.Single();

        await Assert.That(refused.Issue).IsEqualTo(PdfTextEditIssue.Overflow);
        await Assert.That(shrunk.CanApply).IsTrue();
        await Assert.That(shrunk.Size).IsLessThan(refused.Size);
        await Assert.That(allowed.CanApply).IsTrue();
        await Assert.That(atLineEnd.CanApply).IsTrue();
    }

    /// <summary>A phrase that wraps onto the next line is found and refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MultiLineMatchesAreRefused()
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (Hello) Tj 0 -20 Td (World) Tj ET"), null);

        var match = PdfTextSearchEditing.Plan(PdfDocumentPageContent.GetPageContent(document, 0), "Hello World", "x", null).Matches.Single();

        await Assert.That(match.Issue).IsEqualTo(PdfTextEditIssue.MultipleLines);
    }

    /// <summary>A match that starts inside a ligature glyph is refused; one that covers the whole glyph is not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LigaturesAreRefusedWhenSplit()
    {
        using var document = PdfDocumentReader.Open(MappedFontPage("<41> <00660069>", "(Ale)"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var inside = PdfTextSearchEditing.Plan(content, "ile", "x", null).Matches.Single();
        var whole = PdfTextSearchEditing.Plan(content, "file", "x", null).Matches.Single();

        await Assert.That(inside.Issue).IsEqualTo(PdfTextEditIssue.Ligature);
        await Assert.That(whole.CanApply).IsTrue();
    }

    /// <summary>Right-to-left text is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RightToLeftIsRefused()
    {
        using var document = PdfDocumentReader.Open(MappedFontPage("<41> <05D0>", "(AA)"), null);

        var match = PdfTextSearchEditing.Plan(PdfDocumentPageContent.GetPageContent(document, 0), "\u05D0\u05D0", "x", null).Matches.Single();

        await Assert.That(match.Issue).IsEqualTo(PdfTextEditIssue.RightToLeft);
    }

    /// <summary>Text in tagged content is refused unless allowed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TaggedContentIsRefusedUnlessAllowed()
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page("/P << /MCID 0 >> BDC BT /F1 12 Tf 10 100 Td (Tagged) Tj ET EMC"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var refused = PdfTextSearchEditing.Plan(content, "Tagged", "x", null).Matches.Single();
        var allowed = PdfTextSearchEditing.Plan(content, "Tagged", "x", new() { AllowTaggedContent = true }).Matches.Single();

        await Assert.That(refused.Issue).IsEqualTo(PdfTextEditIssue.TaggedContent);
        await Assert.That(allowed.CanApply).IsTrue();
    }

    /// <summary>By default, text inside a form object is not searched or changed, and the plan says so.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FormsAreLeftAloneByDefault()
    {
        using var document = PdfDocumentReader.Open(FormPage("/Fm1 Do /Fm1 Do"), null);

        var plan = PdfTextSearchEditing.Plan(PdfDocumentPageContent.GetPageContent(document, 0), Shared, "x", null);

        await Assert.That(plan.Matches.Count).IsEqualTo(0);
        await Assert.That(plan.Notes.Single()).Contains("form");
    }

    /// <summary>
    /// With forms searched, each drawing of a form gives its own match, and replacing one changes only that drawing: the other
    /// keeps the old text after saving and reopening.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OnlyTheChosenDrawingOfAFormChanges()
    {
        var pdf = FormPage($"/Fm1 Do q 1 0 0 1 0 {-FormShift} cm /Fm1 Do Q");
        PdfTextEditPlan? plan = null;

        var edited = PageObjectSamples.Edit(pdf, content =>
        {
            plan = PdfTextSearchEditing.Plan(content, Shared, Edited, new() { SearchForms = true });
            var upper = plan.Matches.MaxBy(static m => m.Bounds.Top)!;
            _ = PdfTextSearchEditing.Apply(content, plan, [upper]);
        });
        using var reopened = PdfDocumentReader.Open(edited, null);
        var drawings = PdfDocumentPageContent.GetPageContent(reopened, 0).Objects.OfType<PdfFormObject>().ToList();
        var texts = drawings.ConvertAll(static f => string.Concat(f.GetContent().Objects.OfType<PdfTextObject>().Select(static t => t.Text)));
        var newText = drawings[0].GetContent().Objects.OfType<PdfTextObject>().Single(static t => t.Text == Edited);

        await Assert.That(plan!.Matches.Count).IsEqualTo(TwoObjects);
        await Assert.That(plan.Matches[0].Form).IsNotNull();
        await Assert.That(plan.Matches[0].Form).IsNotSameReferenceAs(plan.Matches[1].Form);
        await Assert.That(texts[0]).IsEqualTo(Edited);
        await Assert.That(texts[1]).IsEqualTo(Shared);
        await Assert.That(newText.Glyphs[0].Origin.Y).IsEqualTo(FormBaseline).Within(Tolerance);
    }

    /// <summary>Matches from another plan cannot be applied.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChosenMatchesMustComeFromThePlan()
    {
        using var document = PdfDocumentReader.Open(FormPage("/Fm1 Do"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);
        var plan = PdfTextSearchEditing.Plan(content, Shared, Edited, new() { SearchForms = true });
        var other = PdfTextSearchEditing.Plan(content, Shared, Edited, new() { SearchForms = true });

        await Assert.That(() => PdfTextSearchEditing.Apply(content, plan, [other.Matches[0]])).Throws<ArgumentException>();
    }

    /// <summary>Rotated text is replaced along its own direction, and the result survives saving and reopening.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RotatedTextIsReplacedAlongItsLine()
    {
        var pdf = PageObjectSamples.Page("BT /F1 12 Tf 0 1 -1 0 100 50 Tm (Rotated) Tj ET");

        var edited = PageObjectSamples.Edit(pdf, static content => PdfTextSearchEditing.Apply(content, PdfTextSearchEditing.Plan(content, "Rotated", "Turned", null)));
        using var document = PdfDocumentReader.Open(edited, null);
        var written = PdfDocumentPageContent.GetPageContent(document, 0).Objects.OfType<PdfTextObject>().Single(static t => t.Text.Length > 0);
        var direction = Vector2.Normalize(new(written.TextMatrix.M11 * written.Matrix.M11, written.TextMatrix.M12 + written.Matrix.M12));

        await Assert.That(written.Text).IsEqualTo("Turned");
        await Assert.That(MathF.Abs(direction.Y)).IsEqualTo(1F).Within(Tolerance);
    }

    /// <summary>A plan applies once, belongs to its page content, and dropping the page content before it is applied undoes it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PlansApplyOnceToTheirOwnContent()
    {
        var pdf = PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (Hello) Tj ET");
        using var document = PdfDocumentReader.Open(pdf, null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);
        var plan = PdfTextSearchEditing.Plan(content, "Hello", "Howdy", null);
        using var other = PdfDocumentReader.Open(pdf, null);

        var first = PdfTextSearchEditing.Apply(content, plan);
        var second = PdfTextSearchEditing.Apply(content, plan);

        await Assert.That(first).IsEqualTo(1);
        await Assert.That(second).IsEqualTo(0);
        await Assert.That(() => PdfTextSearchEditing.Apply(PdfDocumentPageContent.GetPageContent(other, 0), plan)).Throws<ArgumentException>();
        await Assert.That(((PdfTextObject)PdfDocumentPageContent.GetPageContent(other, 0).Objects[0]).Text).IsEqualTo("Hello");
    }

    /// <summary>Searching can ignore case.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CaseCanBeIgnored()
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (Hello World) Tj ET"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var exact = PdfTextSearchEditing.Plan(content, "world", ThereWord, null);
        var loose = PdfTextSearchEditing.Plan(content, "world", ThereWord, new() { IgnoreCase = true });

        await Assert.That(exact.Matches.Count).IsEqualTo(0);
        await Assert.That(loose.Matches.Single().Text).IsEqualTo(WorldWord);
    }

    /// <summary>An empty replacement removes the matched text and leaves the rest.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyReplacementsRemoveText()
    {
        var edited = PageObjectSamples.Edit(PageObjectSamples.Page("BT /F1 12 Tf 10 100 Td (Keep Drop) Tj ET"), static content =>
            _ = PdfTextSearchEditing.Apply(content, PdfTextSearchEditing.Plan(content, "Drop", string.Empty, null)));

        var text = await CreatedFiles.TextOfAsync(edited, 0);

        await Assert.That(text).Contains("Keep");
        await Assert.That(text).DoesNotContain("Drop");
    }

    /// <summary>Glyphs with no Unicode text are skipped and noted.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnmappedGlyphsAreNoted()
    {
        using var document = PdfDocumentReader.Open(MappedFontPage("<43> <0043>", "<0042>"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var plan = PdfTextSearchEditing.Plan(content, "B", "C", null);

        await Assert.That(plan.Matches.Count).IsEqualTo(1);
        await Assert.That(plan.Notes.Single()).Contains("1 glyph(s) have no Unicode text");
    }

    /// <summary>A gap between text objects reads as a space, unless one side already has one.</summary>
    /// <param name="show">The content.</param>
    /// <param name="phrase">The phrase that is found.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("BT /F1 12 Tf 10 100 Td (Hello) Tj ET BT /F1 12 Tf 80 100 Td (World) Tj ET", "Hello World")]
    [Arguments("BT /F1 12 Tf 10 100 Td (Hello ) Tj ET BT /F1 12 Tf 80 100 Td (World) Tj ET", "Hello World")]
    [Arguments("BT /F1 12 Tf 10 100 Td (Hello) Tj ET BT /F1 12 Tf 80 100 Td ( World) Tj ET", "Hello World")]
    [Arguments("BT /F1 12 Tf 10 100 Td (Hello) Tj ET BT /F1 12 Tf 37.4 100 Td (World) Tj ET", "HelloWorld")]
    public async Task GapsBetweenObjectsReadAsSpaces(string show, string phrase)
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page(show), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var plan = PdfTextSearchEditing.Plan(content, phrase, "x", null);

        await Assert.That(plan.Matches.Count).IsEqualTo(1);
    }

    /// <summary>Text drawn at size zero is still searched.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ZeroSizeTextIsSearched()
    {
        using var document = PdfDocumentReader.Open(PageObjectSamples.Page("BT /F1 0 Tf 10 100 Td (Hidden) Tj ET BT /F1 12 Tf 10 80 Td (Shown) Tj ET"), null);
        var content = PdfDocumentPageContent.GetPageContent(document, 0);

        var plan = PdfTextSearchEditing.Plan(content, "Hidden", "x", null);

        await Assert.That(plan.Matches.Count).IsEqualTo(1);
    }

    /// <summary>Builds a page that draws a form holding one word.</summary>
    /// <param name="content">The page content that draws the form <c>/Fm1</c>.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] FormPage(string content)
    {
        var pdf = new RenderTestPdf(PageObjectSamples.Size, PageObjectSamples.Size) { Content = content };
        var font = pdf.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var form = pdf.AddStream($"/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources << /Font << /F1 {font} 0 R >> >>", $"BT /F1 12 Tf 10 {FormBaseline} Td (Shared) Tj ET");
        pdf.Resources = $"/XObject << /Fm1 {form} 0 R >>";
        return pdf.ToBytes();
    }

    /// <summary>Builds a page whose font maps code <c>A</c> to other text through a ToUnicode map.</summary>
    /// <param name="mapping">The <c>bfchar</c> entry.</param>
    /// <param name="show">The string to show.</param>
    /// <returns>The PDF bytes.</returns>
    internal static byte[] MappedFontPage(string mapping, string show)
    {
        var pdf = new RenderTestPdf(PageObjectSamples.Size, PageObjectSamples.Size) { Content = $"BT /F1 12 Tf 10 100 Td {show} Tj ET" };
        var cmap = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap 1 begincodespacerange <00> <FF> endcodespacerange "
            + $"1 beginbfchar {mapping} endbfchar endcmap CMapName currentdict /CMap defineresource pop end end";
        var map = pdf.AddStream(string.Empty, cmap);
        var font = pdf.AddObject($"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding /ToUnicode {map} 0 R >>");
        pdf.Resources = $"/Font << /F1 {font} 0 R >>";
        return pdf.ToBytes();
    }
}
