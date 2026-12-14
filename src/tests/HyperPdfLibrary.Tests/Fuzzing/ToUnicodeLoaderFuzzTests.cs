// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks missing, empty and unreadable Unicode maps in a font dictionary.</summary>
public sealed class ToUnicodeLoaderFuzzTests
{
    /// <summary>None of these map sources supplies text, so the font must use its fallback.</summary>
    /// <param name="cancellationToken">Cancels reading the Unicode map.</param>
    [Test]
    public void UnavailableMapsHaveNoMappings(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var damaged = new InvalidDataReadStream([seed]);
        using var file = new StreamPdfByteSource(damaged);
        var font = new PdfDictionary(null);
        foreach (var source in new[] { PdfValue.FromName(KnownName.IdentityH), PdfValue.FromStream(new(new(null), [])), PdfValue.FromStream(new(new(null), file, 0, 1, default, false)) })
        {
            font.Set(KnownName.ToUnicode, source);
            if (ToUnicodeLoader.Load(font, cancellationToken) is not null)
            {
                return false;
            }
        }

        return true;
    });
}
