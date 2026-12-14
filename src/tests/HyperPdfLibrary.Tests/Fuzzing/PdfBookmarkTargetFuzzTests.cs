// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks bookmark targets by writing them and resolving the resulting outline.</summary>
public sealed class PdfBookmarkTargetFuzzTests
{
    /// <summary>The number of generated outlines.</summary>
    private const int Samples = 64;

    /// <summary>The name bound to a position on the first page.</summary>
    private const string Start = "start";

    /// <summary>Editing a bookmark changes its target without changing its identity or title.</summary>
    /// <param name="cancellationToken">Cancels the edits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ResolvesEditedTargets(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            async (left, bold) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var position = PdfExplicitDestination.At(0, left, 1, null);
                var top = PdfExplicitDestination.TopOfPage(0);
                await PdfDocumentNamedDestinations.SetNamedDestinationAsync(document, Start, position, cancellationToken);
                var named = PdfDocumentNamedDestinations.GetNamedDestinations(document).Single();
                await Assert.That(named.Name).IsEqualTo(Start);
                await Assert.That(named.Destination).IsEqualTo(new PdfDestination(0, left, 1, null));
                var group = new PdfBookmarkSpec("group", PdfBookmarkTarget.Nowhere) { IsOpen = true, Children = [new("page", PdfBookmarkTarget.ToPage(top))] };
                var id = await PdfDocumentOutlineEditing.AddBookmarkAsync(document, default, -1, group, cancellationToken);
                var style = PdfBookmarkStyle.Default with { Bold = bold, Italic = !bold };
                await PdfDocumentOutlineEditing.SetBookmarkStyleAsync(document, id, style, cancellationToken);
                PdfBookmarkTarget[] targets =
                [
                    PdfBookmarkTarget.ToNamedDestination(Start),
                    PdfBookmarkTarget.ToPage(PdfExplicitDestination.FitPage(0)),
                    PdfBookmarkTarget.ToUri("https://example.test"),
                    PdfBookmarkTarget.ToNamedAction("NextPage"),
                ];
                foreach (var target in targets)
                {
                    await PdfDocumentOutlineEditing.SetBookmarkTargetAsync(document, id, target, cancellationToken);
                    var item = (await PdfDocumentNavigation.GetOutlineAsync(document, cancellationToken)).Single();
                    await Assert.That(item.Id).IsEqualTo(id);
                    await Assert.That(item.Children.Single().Title).IsEqualTo("page");
                    await Assert.That(item.Style).IsEqualTo(style);
                    await Assert.That(item.Action.HasAction).IsTrue();
                    await Assert.That(item.Title).IsEqualTo("group");
                }

                await PdfDocumentOutlineEditing.RemoveBookmarkAsync(document, id, cancellationToken);
                await Assert.That(PdfDocumentNavigation.GetOutline(document)).IsEmpty();
                await Assert.That(await PdfDocumentNamedDestinations.RemoveNamedDestinationAsync(document, named.Name, cancellationToken)).IsTrue();
            },
            iter: Samples);
}
