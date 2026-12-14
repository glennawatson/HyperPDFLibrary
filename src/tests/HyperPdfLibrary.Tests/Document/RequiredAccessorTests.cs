// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>Checks the accessors that refuse to hand back something missing.</summary>
public sealed class RequiredAccessorTests
{
    /// <summary>A present value comes back, whichever accessor asked for it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PresentValuesComeBack()
    {
        var array = new PdfArray(null);
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.Kids, PdfValue.FromArray(array));
        dictionary.Set(KnownName.Parent, PdfValue.FromDictionary(dictionary));
        array.Add(PdfValue.FromArray(array));
        array.Add(PdfValue.FromDictionary(dictionary));

        await Assert.That(dictionary.RequireArray(KnownName.Kids)).IsSameReferenceAs(array);
        await Assert.That(dictionary.RequireDictionary(KnownName.Parent)).IsSameReferenceAs(dictionary);
        await Assert.That(array.RequireArray(0)).IsSameReferenceAs(array);
        await Assert.That(array.RequireDictionary(1)).IsSameReferenceAs(dictionary);
    }

    /// <summary>A missing value is reported as a damaged document.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MissingValuesAreRefused()
    {
        await Assert.That(static () => PdfValue.Null.RequireArray()).Throws<PdfException>();
        await Assert.That(static () => PdfValue.Null.RequireDictionary()).Throws<PdfException>();
        await Assert.That(static () => PdfValue.Null.RequireStream()).Throws<PdfException>();
        await Assert.That(static () => new PdfDictionary(null).RequireStream(KnownName.Kids)).Throws<PdfException>();
        await Assert.That(static () => new PdfArray(null, 1).RequireArray(0)).Throws<PdfException>();
        await Assert.That(static () => new PdfDictionary(null).RequireOwner()).Throws<PdfException>();
        await Assert.That(static () => new PdfArray(null).RequireOwner()).Throws<PdfException>();
    }
}
