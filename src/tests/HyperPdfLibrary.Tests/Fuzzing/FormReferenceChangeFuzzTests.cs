// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field name changes at component boundaries, both in destinations and in script warnings.</summary>
public sealed class FormReferenceChangeFuzzTests
{
    /// <summary>Only the named field and descendants follow a rename or removal. Warnings recognise both script quoting styles.</summary>
    [Test]
    public void ChangesFollowWholeNameComponents() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (suffix, single) =>
        {
            var old = string.Create(CultureInfo.InvariantCulture, $"group{suffix}");
            var renamed = new FormReferenceChange { OldName = old, NewName = "target" };
            var removed = new FormReferenceChange();
            removed.AddRemoved("other");
            removed.AddRemoved(old);
            var child = $"{old}.name";
            var unrelated = $"{old}suffix";
            var quote = single ? "'" : "\"";
            var script = $"getField({quote}{child}{quote})";
            return renamed.MapName(child) == "target.name" && renamed.MapName(old) == renamed.NewName && renamed.MapName(unrelated) is null
                && removed.MapName(old) is null && removed.IsRemoved(child) && removed.IsRemoved(old) && !removed.IsRemoved(unrelated)
                && renamed.FindMention(script) == old && removed.FindMention(script) == old
                && renamed.FindMention(old) is null && removed.FindMention(old) is null;
        });
}
