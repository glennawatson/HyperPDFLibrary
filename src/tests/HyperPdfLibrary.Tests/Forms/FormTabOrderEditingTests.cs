// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Forms;

/// <summary>Tests for the arguments <see cref="PdfFormTabOrderEditing.Set"/> refuses.</summary>
public sealed class FormTabOrderEditingTests
{
    /// <summary>A null document or widget list is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NullArgumentsAreRefused()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);

        await Assert.That(static () => PdfFormTabOrderEditing.Set(null!, 0, [], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => PdfFormTabOrderEditing.Set(document, 0, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }
}
