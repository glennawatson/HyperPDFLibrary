// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks language values found by a marked-content property lookup.</summary>
public sealed class PdfAMarkedContentLanguageFuzzTests
{
    /// <summary>Only a string value for Lang is checked. Reading the properties does not advance the content reader past its operator.</summary>
    [Test]
    public void PropertyListsPreserveTheOperatorPosition() =>
        Gen.Select(Gen.OneOf("(en)", "(!)", "<21>", "/Other"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (lang, named, defined, broken) =>
        {
            var entries = $"/Other {(broken ? ">" : "[1]")} /Lang {lang}";
            using var doc = StructureDocuments.Open(defined ? $"/Properties << /Prop << /Lang {lang} >> >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var walk = new PdfASyntaxWalk(scan) { Resources = broken && named ? null : doc.Catalog };
            var bytes = Encoding.ASCII.GetBytes(named ? "/Prop BDC" : $"<< {entries} >> BDC");
            var reader = new PdfASyntaxReader(bytes, bytes.Length, scan.Buffer);
            PdfAMarkedContentLanguage.Check(ref reader, walk);
            var emptyPreserved = reader.Position == bytes.Length && scan.Context.FailureOf(PdfARule.LanguageTagPdfA2) is null;
            walk.Operands.Add(new(named ? PdfASyntaxValue.Name : PdfASyntaxValue.Dictionary, 0, 0, 0));
            PdfAMarkedContentLanguage.Check(ref reader, walk);
            var invalid = lang is "(!)" or "<21>";
            return emptyPreserved && reader.Position == bytes.Length && (scan.Context.FailureOf(PdfARule.LanguageTagPdfA2) is not null) == (invalid && !broken && (!named || defined));
        });
}
