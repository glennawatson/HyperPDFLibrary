// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Accessibility;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks profile selection and human review flags in validation rule table rows.</summary>
public sealed class StandardsRuleCatalogFuzzTests
{
    /// <summary>The profile bit mask selects precisely which lists receive a rule, in source order.</summary>
    [Test]
    public void ProfileBitsSelectTheRule() =>
        Gen.Select(Gen.UShort, Gen.OneOf("human", "contrast", "automated"), Gen.UInt).Sample(static (bits, tag, number) =>
        {
            var clause = number.ToString(CultureInfo.InvariantCulture);
            var row = string.Create(CultureInfo.InvariantCulture, $"{bits:X}\tISO\t{clause}\t1\t{tag}\tDescription");
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(row));
            var lists = StandardsRuleCatalog.Load(stream);
            for (var i = 0; i < lists.Length; i++)
            {
                var expected = (bits & (1 << i)) != 0;
                if (expected != (lists[i].Length == 1))
                {
                    return false;
                }

                if (expected && lists[i][0] != new PdfStandardsRule("ISO", clause, "1", "Description", tag != "automated"))
                {
                    return false;
                }
            }

            var link = new StandardsRuleLink("ISO", [clause], [tag]);
            return link.Label == $"ISO {clause} = {tag}";
        });

    /// <summary>A missing table, a missing column or a nonhexadecimal profile mask is not a usable rule catalog.</summary>
    [Test]
    public void DamagedTablesAreRejected() =>
        Gen.OneOf(null, "1\tfew", "Z\tISO\t1\t1\thuman\tDescription").Sample(static row =>
        {
            using var stream = row is null ? null : new MemoryStream(Encoding.UTF8.GetBytes(row));
            try
            {
                _ = StandardsRuleCatalog.Load(stream);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        });
}
