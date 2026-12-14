// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that shared glyph names are copied once when compact fonts are subset.</summary>
public sealed class CffStringTableFuzzTests
{
    /// <summary>Built-in strings keep their IDs and requesting a custom string twice does not add a second entry.</summary>
    [Test]
    public void ReusedStringsKeepTheirSid() => FuzzInputs.Bytes.Sample(static name =>
    {
        var data = CffWriting.SingleIndex(name);
        var strings = CffIndex.Read(data, 0, out _);
        var face = new CffFace(data, false, default, default, strings, [], [], [], [], [], []);
        var table = new CffStringTable(face);
        const int custom = CffStandardData.StandardStringCount;
        var sid = table.Sid(custom);
        return table.Sid(custom - 1) == custom - 1 && sid == custom && table.Sid(custom) == sid && table.ToItems() is [var item] && item.SequenceEqual(name);
    });
}
