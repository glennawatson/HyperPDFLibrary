// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that form font names, including escaped name bytes, uniquely identify embedded programs.</summary>
public sealed class PdfFormDefaultFontsFuzzTests
{
    /// <summary>A slash, space or non-ASCII character in a resource key does not make a second insertion replace it.</summary>
    /// <returns>The generated font edits.</returns>
    [Test]
    public Task ResourceNamesAreComparedAsPdfNames() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(static async (width, asynchronous) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var budget = FuzzInputs.Budget();
            var suffix = width.ToString(CultureInfo.InvariantCulture);
            var info = new PdfTrueTypeFontInfo("Body", [0, 1, 0, 0], [width], [], new(0, 0, 1, 1));
            await Assert.That(FormFieldFonts.FindInForm(doc, null)).IsNull();
            await Assert.That(FormFieldFonts.FindInForm(doc, "0 g")).IsNull();
            foreach (var spelling in new[] { "Body", "A/B", "A B", "é" })
            {
                var name = spelling + suffix;
                var escaped = spelling switch { "A/B" => "A#2FB", "A B" => "A#20B", "é" => "#C3#A9", _ => spelling };
                var appearance = $"/{escaped}{suffix} 1 Tf";
                await Assert.That(() => FormFieldFonts.RequireFont(doc, appearance)).Throws<ArgumentException>();
                if (asynchronous)
                {
                    await PdfFormDefaultFonts.AddFontAsync(doc, name, info, budget.Token);
                }
                else
                {
                    PdfFormDefaultFonts.AddFont(doc, name, info);
                }

                FormFieldFonts.RequireFont(doc, appearance);
                await Assert.That(FormFieldFonts.IsEmbeddedInForm(doc, appearance)).IsTrue();
                var font = FormFieldFonts.FindInForm(doc, appearance);
                await Assert.That(() => PdfFormDefaultFonts.AddFont(doc, name, info, budget.Token)).Throws<ArgumentException>();
                await Assert.That(ReferenceEquals(font, FormFieldFonts.FindInForm(doc, appearance))).IsTrue();
            }
        });

    /// <summary>Type 0 fonts get their program from the descendant, not from the parent dictionary.</summary>
    [Test]
    public void EachDescriptorProgramCountsAsEmbedded() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (composite, missing) =>
        {
            var font = new PdfDictionary(null);
            var target = font;
            if (composite)
            {
                target = new(null);
                font.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Type0));
                if (FormFieldFonts.IsEmbedded(font))
                {
                    return false;
                }

                var children = new PdfArray(null);
                children.Add(PdfValue.FromDictionary(target));
                font.Set(KnownName.DescendantFonts, PdfValue.FromArray(children));
            }

            foreach (var key in new[] { KnownName.FontFile, KnownName.FontFile2, KnownName.FontFile3 })
            {
                var descriptor = new PdfDictionary(null);
                if (!missing)
                {
                    descriptor.Set(key, PdfValue.FromStream(new(new(null), TestFont.Create())));
                }

                target.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
                if (FormFieldFonts.IsEmbedded(font) == missing)
                {
                    return false;
                }

                descriptor.Set(key, PdfValue.FromInteger(1));
                if (FormFieldFonts.IsEmbedded(font))
                {
                    return false;
                }

                descriptor.Set(key, PdfValue.FromStream(new(new(null), [])));
                if (FormFieldFonts.IsEmbedded(font))
                {
                    return false;
                }
            }

            return true;
        });
}
