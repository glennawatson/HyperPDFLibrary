// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks preservation of form defaults and token boundaries when copied font resources collide.</summary>
public sealed class PdfFormDefaultsFuzzTests
{
    /// <summary>The resource name with a space in it.</summary>
    private const string Name = "A#20B";

    /// <summary>The font dictionary used in the source.</summary>
    private const string Font = "<< /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";

    /// <summary>Only a font operand changes. Comments, strings, colour spaces and names before other operators stay byte-for-byte intact.</summary>
    [Test]
    public void FontRenamesKeepOtherTokensAndSkipReservedSuffixes() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (reserve, otherEncoding, otherType) =>
        {
            const string plain = "/A#20B";
            const string prefix = $"% {plain} 9 Tf\n({plain} 9 Tf) Tj {plain} cs {plain} 1 2 {plain} 1 Tr /Untouched 3 Tf ";
            const string sourceForm = $"/AcroForm << /DA ({plain} 7 Tf) /Q 1 /DR << /Font << {plain} 4 0 R >> >> >>";
            var targetFont = $"<< /Subtype /{(otherType ? "TrueType" : "Type1")} /BaseFont /{(otherEncoding ? "Helvetica" : "Courier")} /Encoding /MacRomanEncoding >>";
            var reserved = reserve ? "/A#20B_1 4 0 R" : string.Empty;
            using var source = StructureDocuments.Open(sourceForm, Font);
            using var target = StructureDocuments.Open($"/AcroForm << /DR << /Font << {plain} 4 0 R {reserved} >> >> >>", targetFont);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Check form defaults");
            var defaults = new PdfFormDefaults(new(new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token)));
            var replacement = reserve ? "/A#20B_2" : "/A#20B_1";
            var input = $"{prefix}{(reserve ? plain : "/A#20#42")}% between operands\n7 Tf";
            return defaults.HasTargetForm && defaults.SourceForm is not null && defaults.Quadding == 1
                && Encoding.ASCII.GetString(defaults.Appearance!) == $"{replacement} 7 Tf"
                && Encoding.ASCII.GetString(defaults.RenameFonts(Encoding.ASCII.GetBytes(input))) == $"{prefix}{replacement}% between operands\n7 Tf"
                && defaults.RenameFonts("0 g"u8).AsSpan().SequenceEqual("0 g"u8);
        });

    /// <summary>Copies within one document preserve shared references. Equivalent font definitions in separate files need no rename either.</summary>
    [Test]
    public void SameFontLeavesDefaultsInherited() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (sameStore, indirect) =>
        {
            var form = $"/AcroForm << /DR << /Font << /{Name} {(indirect ? "4 0 R" : Font)} >> >> /DA (/A#20B 7 Tf) >>";
            using var source = StructureDocuments.Open(form, Font);
            using var other = StructureDocuments.Open(form, Font);
            var target = sameStore ? source : other;
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Share fonts");
            var context = new PdfCarryContext(new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token));
            var defaults = new PdfFormDefaults(context);
            return defaults.Renames.Count == 0 && defaults.Appearance is null && defaults.Quadding is null
                && defaults.RenameFonts("/A#20B 7 Tf"u8).AsSpan().SequenceEqual("/A#20B 7 Tf"u8);
        });
}
