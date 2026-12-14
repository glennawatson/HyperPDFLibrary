// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks base font names in owned and detached dictionaries.</summary>
public sealed class PdfNamesFuzzTests
{
    /// <summary>Removing a subset prefix preserves long names. Missing or unspellable names do not create a cache entry.</summary>
    [Test]
    public void OwnedAndDetachedNames() => Gen.Byte.Sample(static seed =>
    {
        using var store = FixTestHelpers.Store();
        var owned = new PdfDictionary(store);
        var detached = new PdfDictionary(null);
        var name = new string((char)('a' + (seed % 0x1A)), byte.MaxValue + 1 + seed);
        var key = store.Names.Intern(Encoding.UTF8.GetBytes($"ABCDEF+{name}"));
        owned.Add(KnownName.BaseFont, PdfValue.FromName(key));
        detached.Add(KnownName.BaseFont, PdfValue.FromName(key));
        if (PdfNames.BaseFontOf(owned) != name || PdfNames.BaseFontOf(detached).Length != 0 || !PdfNames.Spell(owned, default).IsEmpty)
        {
            return false;
        }

        var shortName = $"Face{seed}";
        detached.Set(KnownName.BaseFont, PdfValue.FromName(KnownName.Page));
        if (PdfNames.BaseFontOf(detached) != "Page")
        {
            return false;
        }

        owned.Set(KnownName.BaseFont, PdfValue.FromName(store.Names.Intern(shortName)));
        var context = store.Context;
        try
        {
            store.Context = null;
            var resources = new PdfFontResources();
            return ReferenceEquals(SystemFontMatcher.For(owned, resources), resources.DetachedMatcher)
                && PdfNames.BaseFontOf(owned) == shortName && PdfNames.SpellEntry(owned, KnownName.BaseFont).SequenceEqual(Encoding.UTF8.GetBytes(shortName));
        }
        finally
        {
            store.Context = context;
        }
    });
}
