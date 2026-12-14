// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF names against the complete set of standard blend modes.</summary>
public sealed class PdfBlendModeNamesFuzzTests
{
    /// <summary>Only a name that spells a blend mode is standard, even when nearby enum values represent other PDF keys.</summary>
    [Test]
    public void OnlyStandardNamesMatch() => Gen.Byte.Sample(static seed =>
    {
        var keys = Enum.GetValues<KnownName>();
        var modes = Enum.GetNames<PdfBlendMode>().ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < keys.Length; i++)
        {
            var key = keys[(i + seed) % keys.Length];
            if (PdfBlendModeNames.IsStandard(key) != modes.Contains(key.ToString()))
            {
                return false;
            }
        }

        return true;
    });
}
