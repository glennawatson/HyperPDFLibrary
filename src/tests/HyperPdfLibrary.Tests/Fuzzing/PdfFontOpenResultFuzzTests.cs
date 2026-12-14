// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks successful and refused font opening results.</summary>
public sealed class PdfFontOpenResultFuzzTests
{
    /// <summary>A refusal carries a reason, even when a caller constructed the result without one.</summary>
    [Test]
    public void RefusalsKeepTheirReason() => Gen.Byte.Sample(static seed =>
    {
        var opened = PdfFontSource.Open(TestFont.Create());
        if (!opened.IsEmbeddable || !ReferenceEquals(opened.Source, PdfFontOpenResult.SourceOrThrow(opened)))
        {
            return false;
        }

        foreach (var reason in new[] { null, $"Unreadable face {seed}" })
        {
            var result = new PdfFontOpenResult(null, reason);
            try
            {
                _ = PdfFontOpenResult.SourceOrThrow(result);
                return false;
            }
            catch (PdfException error)
            {
                if (result.IsEmbeddable || result.Refusal != reason || error.Error != PdfError.FontRefused || error.Message != (reason ?? "The font cannot be embedded."))
                {
                    return false;
                }
            }
        }

        return true;
    });
}
