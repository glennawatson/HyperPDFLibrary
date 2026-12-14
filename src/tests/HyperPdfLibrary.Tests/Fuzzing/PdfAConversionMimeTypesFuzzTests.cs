// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that conversion guesses media types by the final file extension and accepts only two nonempty tokens.</summary>
public sealed class PdfAConversionMimeTypesFuzzTests
{
    /// <summary>Tokens accept letters, digits and four punctuation characters, but never spaces, non-ASCII text or a second slash.</summary>
    [Test]
    public void ValidMediaTypesHaveTwoCompleteTokens() =>
        Gen.Select(Gen.OneOf("text", "abc.+_-09", string.Empty, "a b", "x/y", "µ"), Gen.OneOf("json", "ABC.-_+8", string.Empty, "a b", "x/y", "µ"), Gen.Bool)
            .Sample(static (type, subtype, slash) =>
            {
                var value = $"{type}{(slash ? "/" : string.Empty)}{subtype}";
                var parts = value.Split('/');
                const int components = 2;
                return PdfAConversionMimeTypes.IsValid(value) == (parts.Length == components
                    && Array.TrueForAll(parts, static item => item.Length > 0 && item.All(static c => char.IsAsciiLetterOrDigit(c) || "._+-".Contains(c, StringComparison.Ordinal))));
            });

    /// <summary>Each registered extension gives a valid MIME type regardless of case or an earlier extension.</summary>
    /// <param name="extensions">Synonymous extensions.</param>
    /// <param name="mime">The expected type.</param>
    [Test]
    [Arguments("pdf", "application/pdf")]
    [Arguments("xml", "application/xml")]
    [Arguments("json", "application/json")]
    [Arguments("txt", "text/plain")]
    [Arguments("csv", "text/csv")]
    [Arguments("htm html", "text/html")]
    [Arguments("png", "image/png")]
    [Arguments("jpg jpeg", "image/jpeg")]
    [Arguments("gif", "image/gif")]
    [Arguments("tif tiff", "image/tiff")]
    [Arguments("zip", "application/zip")]
    [Arguments("docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [Arguments("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [Arguments("odt", "application/vnd.oasis.opendocument.text")]
    [Arguments("missing", "application/octet-stream")]
    public void FinalExtensionSuppliesTheType(string extensions, string mime) =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample((upper, earlier) =>
        {
            var prefix = earlier ? "document.zip." : "document.";
            return extensions.Split(' ').All(ext => PdfAConversionMimeTypes.Guess($"{prefix}{(upper ? ext.ToUpperInvariant() : ext)}") == mime)
                && PdfAConversionMimeTypes.IsValid(mime) && PdfAConversionMimeTypes.Guess("document") == "application/octet-stream";
        });
}
