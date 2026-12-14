// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the special rows of the PDF 2.0 structure containment table.</summary>
public sealed class StructureContainmentFuzzTests
{
    /// <summary>A heading name denotes the Hn row only when every digit is canonical. Custom names have no prescribed children.</summary>
    [Test]
    public void OnlyCanonicalHeadingsUseTheNumberedRow() =>
        Gen.Select(Gen.UInt, Gen.OneOf(string.Empty, "0", "x"), Gen.OneOf(string.Empty, "x")).Sample(static (number, prefix, suffix) =>
        {
            var name = $"H{prefix}{number.ToString(CultureInfo.InvariantCulture)}{suffix}";
            var canonical = prefix.Length == 0 && suffix.Length == 0 && number != 0;
            var row = StructureContainment.NameOf(name);
            return row == (canonical ? StructureContainment.NumberedHeading : name) && StructureContainment.Knows(row) == canonical && StructureContainment.Allows(row, "Span");
        });

    /// <summary>Only Document may occur at the root. A missing parent name cannot impose an occurrence limit.</summary>
    [Test]
    public void UnknownParentsHaveNoOccurrenceLimit() =>
        Gen.OneOf("Document", "Table", "Art", "Sect", "Caption", "THead", "TFoot").Sample(static name =>
            StructureContainment.AllowsAtRoot(name) == (name == "Document") && StructureContainment.AtMostOnce(null, name) == OnceChild.None);
}
