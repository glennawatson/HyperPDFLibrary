// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks printed web and mail links, including their ranges and surrounding punctuation.</summary>
public sealed class TextLinkParserFuzzTests
{
    /// <summary>The scheme of an email link.</summary>
    private const string MailScheme = "mailto:";

    /// <summary>Valid links with parentheses or square brackets keep matched pairs but exclude sentence punctuation.</summary>
    [Test]
    public void LinksKeepTheirPrintedRange() => Gen.Select(Gen.OneOf("news", "a1", "docs"), Gen.OneOf("()", "[]"), Gen.OneOf("HTTP://", "https://", "ftp://", "www."))
        .Sample(static (label, brackets, scheme) =>
    {
        var printed = $"{scheme}{label}.org/{brackets[0]}x{brackets[1]}";
        var target = scheme == "www." ? $"http://{printed}" : printed;
        var mail = $"a+b@{label}.org";
        const string lead = "See <";
        var content = $"{lead}{printed}{brackets[1]}.,> {mail}...! {MailScheme}{mail}  ";
        var links = TextLinkParser.Extract(Page(content));
        PdfWebLink[] expected =
        [
            new(target, lead.Length, printed.Length),
            new($"{MailScheme}{mail}", content.IndexOf(mail, StringComparison.Ordinal), mail.Length),
            new($"{MailScheme}{mail}", content.IndexOf(MailScheme, StringComparison.Ordinal), MailScheme.Length + mail.Length),
        ];
        return expected.SequenceEqual(links);
    });

    /// <summary>Broken hosts, local parts and domain labels are not turned into links.</summary>
    [Test]
    public void InvalidWordsHaveNoLinks() => Gen.OneOf("a", "docs", "news").Sample(static label =>
    {
        string[] words =
        [
            "www.", $"www.{label}", $"www.{label}./x", $"www.-{label}.org", "http://", "http://?x", MailScheme, "mailto:abc",
            $"a@{label}", $"@{label}.org", $"a@-{label}.org", $"a@{label}..org", $"a@{label}.a", $"a@{label}.a0",
            $".a@{label}.org", $"a.@{label}.org", $"a..b@{label}.org", "@...", $"xwww.{label}.org",
        ];
        return TextLinkParser.Extract(Page(string.Join(" ", words))).Length == 0;
    });

    /// <summary>Makes a plain text page with identity character indexes for testing link ranges.</summary>
    /// <param name="content">The extracted text.</param>
    /// <returns>The page with no layout transformations.</returns>
    private static PdfTextPage Page(string content)
    {
        var page = new PdfPage(0, default, new(null), default);
        var chars = content.Select(static c => default(PdfTextChar) with { Unicode = c }).ToArray();
        return new(page, chars, new int[chars.Length], null, new([], new int[chars.Length], null), content, Enumerable.Range(0, chars.Length).ToArray());
    }
}
