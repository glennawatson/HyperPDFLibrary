// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks script lookup by ISO name and the fallback for an unregistered tag.</summary>
public sealed class UnicodeScriptsFuzzTests
{
    /// <summary>A private script name is kept, and its lowercase spelling supplies the default OpenType tag.</summary>
    [Test]
    public void UnknownTagKeepsItsSpelling() => Gen.Byte.Sample(static seed =>
    {
        var name = $"Qaa{(char)('a' + (seed % 0x1A))}";
        var script = UnicodeScripts.Named(name);
        return script.Name == name && script.Kind == ShapingKind.Default && script.Tags is [var tag] && tag == OtTag.Of(name.ToLowerInvariant());
    });
}
