// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks language selection and ordered author names in the document information crosswalk.</summary>
public sealed class PdfAXmpValuesFuzzTests
{
    /// <summary>A generic x language.</summary>
    private const string GenericX = "x-local";

    /// <summary>An item without a language.</summary>
    private const string NoLanguage = "no-language";

    /// <summary>An item marked with a qualifier other than a language.</summary>
    private const string WrongQualifier = "wrong-qualifier";

    /// <summary>A structured rather than simple item.</summary>
    private const string Nested = "nested";

    /// <summary>The most alternatives or authors in a generated packet.</summary>
    private const int MaximumItems = 6;

    /// <summary>The number of language lists tried, enough that every rare ordering appears.</summary>
    private const int Arrays = 20_000;

    /// <summary>A simple lookup never returns the scalar placeholder of an array or structure.</summary>
    [Test]
    public void OnlySimplePropertiesYieldText() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick(Enum.GetValues<PdfAXmpForm>()))).Sample(
            static form =>
            {
                var node = new PdfAXmpNode("urn:sample", "item", null, "value") { Form = form };
                var packet = new PdfAXmpPacket(true, null, null, [node], null);
                return PdfAXmpValues.Simple(packet, "urn:sample", "item") == (node.IsSimple ? node.Value : null);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>A title prefers its x-default entry, then a generic x entry, then its first entry.</summary>
    [Test]
    public void TitlesFallBackInLanguageOrder() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Char['a', 'w'].Array[1, MaximumItems])).Sample(
            static (generic, fallback, text) =>
            {
                var title = new PdfAXmpNode(PdfAXmpNames.DublinCore, "title", null, string.Empty) { Form = PdfAXmpForm.AltText };
                string[] languages = [new(text), generic ? GenericX : "fr", fallback ? PdfAXmpNames.DefaultLanguage : "de"];
                foreach (var language in languages)
                {
                    var item = new PdfAXmpNode(null, PdfAXmpNode.ItemName, null, language);
                    item.Qualifiers.Add(new(PdfAXmpNode.LanguageQualifier, language));
                    title.Children.Add(item);
                }

                var expected = generic ? languages[1] : languages[0];
                if (fallback)
                {
                    expected = PdfAXmpNames.DefaultLanguage;
                }

                return PdfAXmpValues.DefaultText(new(true, null, null, [title], null), nameof(title)) == expected;
            });

    /// <summary>Author arrays preserve all entries in order only when every item is simple. Localized text prefers x-default and then a generic x language.</summary>
    [Test]
    public void AlternativeTextAndAuthorsPreserveItemOrder() =>
        Gen.Select(Gen.OneOf("en", GenericX, "x-default", NoLanguage, WrongQualifier, Nested).Array[0, MaximumItems], Gen.Bool).Sample(
            static (languages, structured) =>
            {
                var title = new PdfAXmpNode(PdfAXmpNames.DublinCore, "title", null, string.Empty) { Form = structured ? PdfAXmpForm.AltText : PdfAXmpForm.None };
                var author = new PdfAXmpNode(PdfAXmpNames.DublinCore, "creator", null, string.Empty) { Form = structured ? PdfAXmpForm.Ordered : PdfAXmpForm.None };
                foreach (var language in languages)
                {
                    var item = new PdfAXmpNode(null, PdfAXmpNode.ItemName, null, language) { Form = language == Nested ? PdfAXmpForm.Struct : PdfAXmpForm.None };
                    if (language != NoLanguage)
                    {
                        item.Qualifiers.Add(new(language == WrongQualifier ? "other" : PdfAXmpNode.LanguageQualifier, language));
                    }

                    title.Children.Add(item);
                    author.Children.Add(item);
                }

                var packet = new PdfAXmpPacket(true, null, null, [title, author], null);
                var creators = PdfAXmpValues.Creators(packet);
                var firstInvalid = Array.FindIndex(languages, static s => s is NoLanguage or WrongQualifier or Nested);
                var firstDefault = Array.IndexOf(languages, PdfAXmpNames.DefaultLanguage);
                var expected = Array.Find(languages, static s => s == GenericX) ?? languages.FirstOrDefault();
                if (firstDefault >= 0)
                {
                    expected = PdfAXmpNames.DefaultLanguage;
                }

                if (!structured || (firstInvalid >= 0 && (firstDefault < 0 || firstInvalid < firstDefault)))
                {
                    expected = null;
                }

                return PdfAXmpValues.DefaultText(packet, nameof(title)) == expected && (structured && !languages.Contains(Nested, StringComparer.Ordinal)
                    ? creators is not null && creators.SequenceEqual(languages)
                    : creators is null);
            },
            iter: Arrays);
}
