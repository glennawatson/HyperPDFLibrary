// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks what writing needs before it starts: a structure tree for tags.</summary>
public sealed class RenderStateTests
{
    /// <summary>A structure node cannot be written to a document that is not tagged.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ElementsNeedATaggedDocument()
    {
        var state = new RenderState(CompositionKit.CreateCreator(false));

        await Assert.That(() => state.GetElement(new("P", null, PdfTagOptions.Default))).Throws<PdfException>();
    }
}
