// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks action dispatch against host decisions and local state changes.</summary>
public sealed class PdfActionRunnerFuzzTests
{
    /// <summary>The number of generated dispatch scenarios.</summary>
    private const int Samples = 48;

    /// <summary>The viewer command placed before the navigation actions.</summary>
    private const string NextPage = "NextPage";

    /// <summary>Each viewer action is offered to the host in chain order; data-only actions are skipped.</summary>
    /// <param name="cancellationToken">Cancels the chain.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DispatchesByActionKind(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            async (page, accept) =>
            {
                using var document = PdfDocumentReader.Open(FormRuntimeSamples.Create(string.Empty), null);
                var host = new RecordingActionHost { Accepts = accept };
                var runner = new PdfActionRunner(document, host);
                var asked = accept ? PdfActionResult.Ran : PdfActionResult.Declined;
                PdfAction[] navigation =
                [
                    new GoToAction(new(page, null, null, null)),
                    new UriAction("https://example.test"),
                    new RemoteGoToAction("external.pdf", page) { NamedDestination = "start" },
                    new LaunchAction("file"),
                    new EmbeddedGoToAction("item") { Targets = [new("C", "child", page, null, null, null)] },
                ];
                var chain = Node(document, new NamedAction(NextPage)) with { Next = [.. navigation.Select(action => Node(document, action))] };
                await Assert.That(await runner.RunAsync(chain, page, cancellationToken)).IsEqualTo(asked);
                await Assert.That(host.Navigated.SequenceEqual(navigation)).IsTrue();
                await Assert.That(host.Named.Single()).IsEqualTo(NextPage);
                await Assert.That(await runner.RunAsync(Node(document, new SubmitFormAction("form", [], 0)), cancellationToken)).IsEqualTo(asked);
                await Assert.That(host.Submissions.Single().Url).IsEqualTo("form");
                await Assert.That(await runner.RunAsync(Node(document, new ImportDataAction("import.fdf")), cancellationToken))
                    .IsEqualTo(accept ? PdfActionResult.Ran | PdfActionResult.Changed : PdfActionResult.Declined);
                await Assert.That(host.Imports.Single().File).IsEqualTo("import.fdf");
                PdfAction[] skipped =
                [
                    default, new UnsupportedAction("other"), new SoundAction(null, page, false, false, false),
                    new MovieAction("movie", null, "Play"), new RenditionAction(0, null, null, null),
                    new TransAction(new("R", page, "H", "I", 0, 1, false, null)), new GoTo3DViewAction(null, null, "F", null),
                    new RichMediaExecuteAction(null, null, "Play", null), new ThreadAction(null, null, page, null, null), new GoToDpAction(null),
                ];
                foreach (var action in skipped)
                {
                    await Assert.That(action.IsNavigation).IsFalse();
                    await Assert.That(await runner.RunAsync(Node(document, action), cancellationToken)).IsEqualTo(PdfActionResult.Skipped);
                }

                foreach (var action in navigation.Append(new JavaScriptAction("data")).Append(new NamedAction(NextPage)))
                {
                    await Assert.That(action.IsNavigation).IsTrue();
                }
            },
            iter: Samples);

    /// <summary>The host is called only on matching document and page events.</summary>
    /// <param name="cancellationToken">Cancels event dispatch.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task RunsMatchingEvents(CancellationToken cancellationToken) =>
        Gen.Bool.SampleAsync(
            async hasOpen =>
            {
                using var document = PdfDocumentReader.Open(FormRuntimeSamples.Create(string.Empty, hasOpen ? "/OpenAction [3 0 R /Fit]" : string.Empty), null);
                var host = new RecordingActionHost();
                var runner = new PdfActionRunner(document, host);
                await Assert.That(await runner.RunDocumentOpenedAsync(cancellationToken)).IsEqualTo(hasOpen ? PdfActionResult.Ran : PdfActionResult.None);
                await Assert.That(await runner.RunPageOpenedAsync(0, cancellationToken)).IsEqualTo(PdfActionResult.Ran);
                await Assert.That(await runner.RunPageClosedAsync(0, cancellationToken)).IsEqualTo(PdfActionResult.None);
                await Assert.That(await runner.RunPageOpenedAsync(-1, cancellationToken)).IsEqualTo(PdfActionResult.None);
                await Assert.That(await runner.RunDocumentEventAsync("WC", cancellationToken)).IsEqualTo(PdfActionResult.Ran);
                await Assert.That(host.Named.SequenceEqual(["FirstPage", "Close"])).IsTrue();
            },
            iter: Samples);

    /// <summary>Layer actions apply in order; unknown ids and repeated requests leave visibility unchanged.</summary>
    /// <param name="cancellationToken">Cancels the actions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReportsLocalChangesOnlyOnce(CancellationToken cancellationToken) =>
        Gen.Bool.Array[1, Samples].SampleAsync(
            async requests =>
            {
                using var document = PdfDocumentReader.Open(FormRuntimeSamples.Create(string.Empty), null);
                var runner = new PdfActionRunner(document, new RecordingActionHost());
                var layers = PdfDocumentLayers.GetOptionalContent(document);
                var layer = layers.Layers.Single();
                var visible = layer.IsVisible;
                foreach (var wanted in requests)
                {
                    var action = new SetOcgStateAction([new(wanted ? "ON" : "OFF", [new(-1, 0), new(layer.Id, 0)])], true);
                    var result = await runner.RunAsync(Node(document, action), cancellationToken);
                    await Assert.That(result).IsEqualTo(wanted == visible ? PdfActionResult.Ran : PdfActionResult.Ran | PdfActionResult.LayersChanged);
                    await Assert.That(layers.Layers.Single().IsVisible).IsEqualTo(wanted);
                    visible = wanted;
                }

                var toggle = new SetOcgStateAction([new("Toggle", [new(layer.Id, 0)])], true);
                await Assert.That(await runner.RunAsync(Node(document, toggle), cancellationToken)).IsEqualTo(PdfActionResult.Ran | PdfActionResult.LayersChanged);
                foreach (var local in new PdfAction[] { new ResetFormAction([], 0), new HideAction(["Qty"], true) })
                {
                    await Assert.That(await runner.RunAsync(Node(document, local), cancellationToken)).IsEqualTo(PdfActionResult.Ran | PdfActionResult.Changed);
                }

                await Assert.That(await runner.RunAsync(Node(document, new HideAction(["missing"], true)), cancellationToken)).IsEqualTo(PdfActionResult.Ran);
            },
            iter: Samples);

    /// <summary>Wraps one action in an unchained node.</summary>
    /// <param name="document">The owner of the backing dictionary.</param>
    /// <param name="action">The action.</param>
    /// <returns>The node.</returns>
    private static PdfActionNode Node(PdfDocument document, PdfAction action) => new(string.Empty, action, [], new(document.Objects));
}
