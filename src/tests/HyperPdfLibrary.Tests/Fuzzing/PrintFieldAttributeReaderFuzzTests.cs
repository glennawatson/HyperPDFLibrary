// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks print-field attribute precedence and preserves private name spellings byte for byte.</summary>
public sealed class PrintFieldAttributeReaderFuzzTests
{
    /// <summary>The number of attribute sets tried, enough that every role appears.</summary>
    private const int Samples = 2000;

    /// <summary>Private names a byte away from a standard role or state keep their original spelling.</summary>
    [Test]
    public void NearMatchesAreNeverCanonicalised() =>
        Gen.Char['A', 'Z'].Sample(static replacement =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var names = document.Objects.Names;
            var dictionary = new PdfDictionary(document.Objects, 1);
            var role = names.Intern("Role"u8);
            foreach (var name in new[] { "rb", "cb", "pb", "tv", "lb", "on", "off", "neutral" })
            {
                dictionary.Set(role, PdfValue.FromName(names.Intern(System.Text.Encoding.UTF8.GetBytes(name))));
                if (PrintFieldAttributeReader.Read(dictionary, names, default, budget.Token).Role != name)
                {
                    return false;
                }

                for (var index = 0; index < name.Length; index++)
                {
                    var value = string.Concat(name.AsSpan(0, index), replacement.ToString(), name.AsSpan(index + 1));
                    dictionary.Set(role, PdfValue.FromName(names.Intern(System.Text.Encoding.UTF8.GetBytes(value))));
                    if (PrintFieldAttributeReader.Read(dictionary, names, default, budget.Token).Role != value)
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>A previously chosen field wins; otherwise a name in the canonical entry wins over the legacy entry.</summary>
    [Test]
    public void CanonicalNamesAndPriorAttributesHavePrecedence() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("rb", "cb", "pb", "tv", "lb", "ab", "rX", "x", "custom", "oXX", "nxxxxxx")),
            Gen.Const(shape.Pick("on", "off", "neutral")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (role, state, canonical, prior) =>
            {
                var entry = canonical ? $"/Checked /{state}" : "/Checked false";
                using var document = StructureDocuments.Open($"/Role /{role} {entry} /checked /private /Desc (Label)");
                using var budget = FuzzInputs.Budget();
                var existing = prior ? new PdfPrintFieldAttributes("old", "old", "old") : default;
                var result = PrintFieldAttributeReader.Read(document.Catalog, document.Objects.Names, existing, budget.Token);
                var expected = new PdfPrintFieldAttributes(role, canonical ? state : "private", "Label");
                var absent = PrintFieldAttributeReader.Read(new(document.Objects, 0), document.Objects.Names, default, budget.Token);
                return result == (prior ? existing : expected) && absent == default;
            },
            iter: Samples);
}
