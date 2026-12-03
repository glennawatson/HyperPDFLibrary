// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks the compose report, the notes it gathers about loops and unsettled passes, and strict composing.</summary>
public sealed class PdfComposeReportTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The id of the block a reference looks ahead to.</summary>
    private const string Later = "later";

    /// <summary>The id of a block with no fragments.</summary>
    private const string Empty = "empty";

    /// <summary>Cross-references that show each other's text in a loop are reported as errors, and the rest are not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReferenceLoopsAreErrors()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(
            creator,
            PageHeight,
            PdfParagraph.Of(new PdfRun("a "), Text("b"), new PdfCrossReference("b")) with { Id = "a" },
            PdfParagraph.Of(new PdfRun("b "), Text("a")) with { Id = "b" },
            PdfParagraph.Of(new PdfRun("c "), Text("a"), Text("nowhere")) with { Id = "c" },
            PdfParagraph.Of("plain") with { Id = "d" });

        var report = PdfComposer.Plan(creator, composition, null, CancellationToken.None);

        await Assert.That(report.HasErrors).IsTrue();
        await Assert.That(report.Diagnostics.Count(static d => d.Issue == PdfComposeIssue.ReferenceCycle)).IsEqualTo(1);
    }

    /// <summary>References that still change on the last pass allowed are reported, and the last pass is kept.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnsettledPassesAreReported()
    {
        var creator = CompositionKit.CreateCreator(false);
        var report = PdfComposer.Plan(creator, ForwardReference(creator), new() { MaximumPasses = 1 }, CancellationToken.None);

        await Assert.That(report.Passes).IsEqualTo(1);
        await Assert.That(report.HasErrors).IsFalse();
        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.LayoutNotSettled)).IsTrue();
    }

    /// <summary>A strict composition fails on a note at its severity, and goes on past notes below it, such as an unsettled pass.</summary>
    /// <param name="severity">The strict severity.</param>
    /// <param name="fails">Whether the composition is expected to fail.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfComposeSeverity.Warning, true)]
    [Arguments(PdfComposeSeverity.Error, false)]
    public async Task StrictCompositionsFailAtTheirSeverity(PdfComposeSeverity severity, bool fails)
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = ForwardReference(creator);
        var options = new PdfComposeOptions { Strict = true, StrictSeverity = severity, MaximumPasses = 1 };

        var compose = () => PdfComposer.Compose(creator, composition, options, CancellationToken.None);

        if (fails)
        {
            var exception = await Assert.That(compose).Throws<PdfCompositionException>();
            await Assert.That(exception!.Report.Diagnostics).IsNotEmpty();
            await Assert.That(exception.Message).Contains("the first is");
        }
        else
        {
            await Assert.That(compose).ThrowsNothing();
        }
    }

    /// <summary>A block id that was not captured is not found, and a block with no fragments is on no page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MissingBlocksAreNotFound()
    {
        var report = new PdfComposeReport(1, []) { Blocks = [new(Empty, [])] };

        await Assert.That(report.FindBlock("missing")).IsNull();
        await Assert.That(report.FindBlock(Empty)!.FirstPage).IsEqualTo(0);
        await Assert.That(report.FindBlock(Empty)!.LastPage).IsEqualTo(0);
        await Assert.That(report.HasErrors).IsFalse();
    }

    /// <summary>The exception made without a report has an empty one, and the message it is given.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ExceptionsWithoutAReportHaveAnEmptyOne()
    {
        var inner = new InvalidOperationException("inner");
        PdfCompositionException[] exceptions = [new(), new("custom"), new("wrapped", inner), new(new PdfComposeReport(0, []))];

        await Assert.That(exceptions.Select(static e => e.Message)).IsEquivalentTo(["The composition failed.", "custom", "wrapped", "The composition failed."]);
        await Assert.That(Array.TrueForAll(exceptions, static e => e.Report.Diagnostics.Count == 0)).IsTrue();
        await Assert.That(exceptions[2].InnerException).IsSameReferenceAs(inner);
    }

    /// <summary>Makes a document with a reference to a page after it, which takes two passes to settle.</summary>
    /// <param name="creator">The document the composition is for.</param>
    /// <returns>The composition.</returns>
    private static PdfComposition ForwardReference(PdfDocumentCreator creator) => CompositionKit.Compose(
        creator,
        PageHeight,
        PdfParagraph.Of(new PdfRun("See "), PdfCrossReference.ToPage(Later)),
        PdfPageBreak.Instance,
        PdfParagraph.Of(Later) with { Id = Later });

    /// <summary>Makes a reference that shows its target's text.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The reference.</returns>
    private static PdfCrossReference Text(string target) => new(target) { Display = PdfReferenceDisplay.Text };
}
