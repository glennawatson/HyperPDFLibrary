// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inline filter precedence and the position at which the content reader resumes after an image.</summary>
public sealed class PdfAInlineImageSyntaxFuzzTests
{
    /// <summary>Only arrays of names specify filters. A short key wins over a long key irrespective of order.</summary>
    [Test]
    public void FilterListsAreClassifiedAfterChoosingTheKey() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("/LZW", "/LZWDecode", "/Fl", "/JPXDecode", "[/AHx /LZW]", "[/LZW /DCT]", "[/LZW true]", "null")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (filter, abbreviated, before) =>
            {
                var entry = abbreviated ? $"/F {filter}" : $"/Filter {filter}";
                var other = !abbreviated ? string.Empty : "/Filter /Fl";
                var syntax = before ? $"{entry} {other}" : $"{other} {entry}";
                using var buffer = new PdfASyntaxBuffer();
                var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes($"{syntax} /W 1 /CS /G ID xEI Q"), 0, buffer);
                var findings = new PdfAObjectFindings();
                var read = PdfAInlineImageSyntax.Read(ref reader, findings, new());
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                findings.Commit(context, "image");
                var lzw = filter.Contains("LZW", StringComparison.Ordinal) && !filter.Contains("true", StringComparison.Ordinal);
                return read && (context.FailureOf(PdfARule.InlineFilterLzwForbidden) is not null) == lzw
                    && (context.FailureOf(PdfARule.InlineFilterAllowed) is not null) == (lzw || filter == "/JPXDecode");
            });

    /// <summary>An apparent EI must have enough data, legal whitespace and a readable next operand or operator.</summary>
    [Test]
    public void ImageEndRequiresARecognizedFollowingToken() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Q", "true", "false", "null", "3", "/Name", ">", "unknown")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (token, longLength, noSpace, finalEnd) =>
            {
                const int minimumLength = 8;
                var prefix = longLength ? "/Length 8" : "/Length 99 /L 0";
                var data = $"{prefix} ID xEI{(noSpace ? string.Empty : " ")}{token} {(finalEnd ? "EI Q" : string.Empty)}";
                using var buffer = new PdfASyntaxBuffer();
                var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes(data), 0, buffer);
                var read = PdfAInlineImageSyntax.Read(ref reader, new(), new());
                var first = !longLength && !noSpace && token is not (">" or "unknown");
                var expected = first ? data.IndexOf("EI", StringComparison.Ordinal) + "EI".Length : data.Length;
                if (!first && finalEnd && (!longLength || data.LastIndexOf("EI", StringComparison.Ordinal) + "EI".Length - data.IndexOf("xEI", StringComparison.Ordinal) >= minimumLength))
                {
                    expected = data.LastIndexOf("EI", StringComparison.Ordinal) + "EI".Length;
                }

                return read && reader.Position == expected;
            });

    /// <summary>An EI followed by a token that cannot be read does not end the image.</summary>
    [Test]
    public void ABrokenTokenDoesNotEndTheImage() =>
        Gen.Int[1, 1 + 1].Sample(static spaces =>
        {
            var data = $"/L 0 ID xEI{new string(' ', spaces)}> ";
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes(data), 0, buffer);
            return PdfAInlineImageSyntax.Read(ref reader, new(), new()) && reader.Position == data.Length;
        });

    /// <summary>A broken key value or a missing ID prevents the dictionary from being read; an empty image still starts with ID.</summary>
    [Test]
    public void MissingDataOperatorRejectsTheImage() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick("/F >", "/Filter >", "/Other ]", "/W 1", "/F [/LZW", "/F [>", "ID", "ID/EI", "/L true ID xEI"))).Sample(static data =>
        {
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes(data), 0, buffer);
            return PdfAInlineImageSyntax.Read(ref reader, new(), new()) == data.Contains("ID", StringComparison.Ordinal);
        });
}
