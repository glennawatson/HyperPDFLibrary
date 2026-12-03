// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks what writing needs before it starts: a structure tree for tags, and a laid out paragraph for its node and text.</summary>
public sealed class RenderStateTests
{
    /// <summary>A structure node cannot be written to a document that is not tagged.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ElementsNeedATaggedDocument()
    {
        var state = new RenderState(CompositionKit.CreateCreator(false));

        await Assert.That(() => state.GetElement(new("P", null, PdfTagOptions.Default))).Throws<InvalidOperationException>();
    }

    /// <summary>A paragraph not laid out yet has no structure node and no text for a target.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ParagraphsHaveNoNodeBeforeLayout()
    {
        var creator = CompositionKit.CreateCreator(false);
        var env = new LayoutEnv(CompositionKit.Compose(creator, CompositionKit.PageWidth, PdfParagraph.Of("text")), DateTimeOffset.UnixEpoch, false);
        var flow = new ParagraphFlow(env, PdfParagraph.Of("text"), ParagraphAdjust.None, null);

        await Assert.That(flow.Node).IsNull();
        await Assert.That(flow.TargetText).IsNull();
    }
}
