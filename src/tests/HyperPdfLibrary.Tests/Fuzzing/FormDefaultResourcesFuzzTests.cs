// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that form default resources retain existing font names and their original storage.</summary>
public sealed class FormDefaultResourcesFuzzTests
{
    /// <summary>The generated normal appearance stream.</summary>
    private const int Appearance = 5;

    /// <summary>The value of the font resource contributed by the stream.</summary>
    private const int AddedFontValue = 42;

    /// <summary>Merging the same appearance twice keeps the original font and adds the missing one only once.</summary>
    [Test]
    public void MergingFontResourcesIsIdempotent() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (indirect, tag) =>
        {
            var name = $"F{tag}";
            const string form = "<< /Fields [] /DR << /Font << /Keep 12 >> >> >>";
            using var doc = StructureDocuments.Open(
                $"/AcroForm {(indirect ? "4 0 R" : form)}",
                form,
                MiniPdf.Stream($"/Resources << /Font << /Keep 24 /{name} 42 >> >>", string.Empty));
            var stream = StoreReading.Resolve(doc.Objects, PdfValue.FromReference(new(Appearance, 0))).AsStream()!;
            FormDefaultResources.AddFonts(doc.Objects, stream);
            var merged = doc.Catalog.GetDictionary(KnownName.AcroForm)!;
            FormDefaultResources.AddFonts(doc.Objects, stream);
            var fonts = merged.GetDictionary(KnownName.DR)!.GetDictionary(KnownName.Font)!;
            return ReferenceEquals(merged, doc.Catalog.GetDictionary(KnownName.AcroForm)) && doc.Catalog.GetRaw(KnownName.AcroForm).IsReference == indirect
                && fonts.GetInt32(doc.Objects.Names.Intern("Keep")) != stream.Dictionary.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.Font)!.GetInt32(doc.Objects.Names.Intern("Keep"))
                && fonts.GetInt32(doc.Objects.Names.Intern(name)) == AddedFontValue;
        });
}
