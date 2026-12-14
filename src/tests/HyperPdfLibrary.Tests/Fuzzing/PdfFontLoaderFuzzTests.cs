// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that preparing a font asynchronously selects the same kind and character metrics as a direct load.</summary>
public sealed class PdfFontLoaderFuzzTests
{
    /// <summary>Detached dictionaries and dictionaries owned by a document both support synchronous and asynchronous loading.</summary>
    /// <param name="cancellationToken">Cancels font preparation.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PreparedFontsMatchDirectLoads(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
        async (code, attached) =>
    {
        using var store = FixTestHelpers.Store();
        store.Context = new(null, null, cancellationToken);
        var dictionary = new PdfDictionary(attached ? store : null);
        foreach (var kind in new[] { KnownName.Type0, KnownName.Type3, KnownName.TrueType, KnownName.Type1 })
        {
            dictionary.Set(KnownName.Subtype, PdfValue.FromName(kind));
            var prepared = await PdfFontLoader.LoadAsync(dictionary, cancellationToken);
            var direct = PdfFontLoader.Load(dictionary);
            if (kind == KnownName.Type0)
            {
                if (prepared is not null || direct is not null)
                {
                    return false;
                }
            }
            else if (prepared is null || direct?.GetType() != prepared.GetType() || !ReferenceEquals(prepared.Dictionary, dictionary)
                || prepared.IsType3 != (kind == KnownName.Type3) || prepared.IsBold != direct.IsBold || !FuzzInputs.Near(prepared.GetWidth(code), direct.GetWidth(code)))
            {
                return false;
            }
        }

        return true;
    },
        iter: 0x10);
}
