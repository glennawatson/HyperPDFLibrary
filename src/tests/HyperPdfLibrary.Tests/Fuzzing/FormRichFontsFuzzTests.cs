// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks rich text font family selection and local and document resource reuse.</summary>
public sealed class FormRichFontsFuzzTests
{
    /// <summary>Runs sharing the same family, weight and slant reuse a font regardless of size or decoration.</summary>
    [Test]
    public void FontsAreSharedByResourceName() =>
        Gen.Select(Gen.Enum<RichFamily>(), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (family, bold, italic, cached) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var fonts = cached ? new PdfFontCache(null) : null;
            var field = FormFont.CreateFallback(doc.Objects, fonts);
            var style = RichStyle.None with { Family = family, Bold = bold, Italic = italic };
            var used = default(FormFontSet);
            try
            {
                var first = FormRichFonts.Resolve(doc.Objects, field, style, ref used, fonts);
                var next = FormRichFonts.Resolve(doc.Objects, field, style with { Underline = true }, ref used, fonts);
                var inherits = family == RichFamily.Inherit && !bold && !italic;
                var resources = new FormResourceSet(doc.Objects, used.AsSpan(), default);
                var alternate = FormFont.CreateFallback(doc.Objects);
                return ReferenceEquals(first, next) && ReferenceEquals(first, field) == inherits && used.Count == 1
                    && ReferenceEquals(used.Use(next), next) && ReferenceEquals(used.Find(first.Name), first)
                    && resources.Matches([first], default) && !resources.Matches([alternate], default);
            }
            finally
            {
                used.Dispose();
            }
        });
}
