// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks quoted names at the start of coordinate-system definitions.</summary>
public sealed class WellKnownTextNamesFuzzTests
{
    /// <summary>Doubling every quote in a generated name and enclosing it in quotes preserves the original name.</summary>
    [Test]
    public void QuotedNameSurvivesEscaping() =>
        Gen.Select(Gen.String, Gen.Bool, Gen.Bool).Sample(static (name, bracket, trailing) =>
        {
            const string quote = "\"";
            var prefix = bracket ? "PROJCS[ " : "GEOGCS(\t";
            var escaped = name.Replace(quote, quote + quote, StringComparison.Ordinal);
            var source = $"{prefix}{quote}{escaped}{quote}{(trailing ? ",UNIT[]" : string.Empty)}";
            return WellKnownTextNames.Read(source) == name && WellKnownTextNames.Read($"{prefix}{quote}{escaped}") is null
                && WellKnownTextNames.Read(prefix) is null && WellKnownTextNames.Read($"{prefix}unquoted") is null && WellKnownTextNames.Read(null) is null;
        });
}
