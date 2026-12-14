// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>Tests that the process ink names are the colorant names of ISO 32000-2, 8.6.6.4.</summary>
public sealed class PdfProcessColorantsTests
{
    /// <summary>The four process inks have their standard names.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ProcessInksHaveTheirStandardNames()
    {
        await Assert.That(PdfProcessColorants.Cyan).IsEqualTo("Cyan");
        await Assert.That(PdfProcessColorants.Magenta).IsEqualTo("Magenta");
        await Assert.That(PdfProcessColorants.Yellow).IsEqualTo("Yellow");
        await Assert.That(PdfProcessColorants.Black).IsEqualTo("Black");
    }
}
