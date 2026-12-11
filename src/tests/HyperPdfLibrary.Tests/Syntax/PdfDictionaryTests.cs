// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Syntax;

/// <summary>Tests for <see cref="PdfDictionary"/> entries that a damaged file repeats.</summary>
public sealed class PdfDictionaryTests
{
    /// <summary>The value of the earlier duplicate entry.</summary>
    private const int EarlierValue = 1;

    /// <summary>The value of the later duplicate entry.</summary>
    private const int LaterValue = 2;

    /// <summary>Removing a key that appears twice removes both entries, so the earlier one does not come back.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RemoveDropsEveryDuplicateEntry()
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Add(KnownName.Parent, PdfValue.FromInteger(EarlierValue));
        dictionary.Add(KnownName.Type, PdfValue.FromName(KnownName.Pages));
        dictionary.Add(KnownName.Parent, PdfValue.FromInteger(LaterValue));

        var removed = dictionary.Remove(KnownName.Parent);

        await Assert.That(removed).IsTrue();
        await Assert.That(dictionary.ContainsKey(KnownName.Parent)).IsFalse();
        await Assert.That(dictionary.Count).IsEqualTo(1);
        await Assert.That(dictionary.IsName(KnownName.Type, KnownName.Pages)).IsTrue();
    }
}
