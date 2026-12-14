// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named file specifications and the content of attachments, including embedded documents of different PDF/A parts.</summary>
public sealed class PdfAEmbeddedFileRulesFuzzTests
{
    /// <summary>The recursion bound on nested documents.</summary>
    private const int NestingLimit = 32;

    /// <summary>The first extra object, the file specification.</summary>
    private const int FileNumber = 4;

    /// <summary>A direct file specification has no object number for an AF reference to associate.</summary>
    [Test]
    public void DirectSpecificationsAreNotIndirectAssociations() =>
        Gen.Bool.Sample(
            static associated =>
            {
                using var doc = StructureDocuments.Open($"/K << /Type /Filespec >> {(associated ? "/AF [<< /Type /Filespec >>]" : string.Empty)}");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA3B, budget.Token);
                PdfAEmbeddedFileRules.Check(context);
                return context.FailureOf(PdfARule.FileSpecificationAssociated) is not null;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>A stream needs a MIME name with exactly one slash. Association, names and relationship are separate requirements.</summary>
    [Test]
    public void FileSpecificationsValidateNamesAndMimeTokens() =>
        Gen.Select(
            Gen.OneOf("/text#2Fplain", "/a.-_+8#2Fb", "/bad", "/#2Fend", "/start#2F", "/a#2Fb#2Fc", "/a#20b#2Fc", "(text/plain)"),
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            Gen.Bool).Sample(
                static (mime, embedded, named, unicode, related, associated) =>
            {
                var names = $"{(named ? "/F (plain)" : string.Empty)} {(unicode ? "/UF (plain)" : string.Empty)}";
                using var doc = StructureDocuments.Open(
                    $"/Names << /EmbeddedFiles << /Names [(a) 4 0 R (orphan)] >> >> {(associated ? "/AF [4 0 R]" : string.Empty)}",
                    $"<< /Type /Filespec {names} {(embedded ? "/EF << /Unix 5 0 R /DOS null >>" : string.Empty)} {(related ? "/AFRelationship /Data" : string.Empty)} >>",
                    $"<< /Length 1 /Subtype {mime} >>\nstream\nx\nendstream");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA3B, budget.Token);
                PdfAEmbeddedFileRules.Check(context);
                var media = mime is "/text#2Fplain" or "/a.-_+8#2Fb";
                return (context.FailureOf(PdfARule.EmbeddedFileMimeType) is not null) == (embedded && !media)
                    && (context.FailureOf(PdfARule.FileSpecificationEmbeddedFileForbidden) is not null) == embedded
                    && (context.FailureOf(PdfARule.FileSpecificationNames) is not null) == (embedded && !(named && unicode))
                    && (context.FailureOf(PdfARule.FileSpecificationRelationship) is not null) == (embedded && !related)
                    && (context.FailureOf(PdfARule.FileSpecificationRelationshipRequired) is not null) != related
                    && (context.FailureOf(PdfARule.FileSpecificationAssociated) is not null) != associated;
            },
                iter: FuzzInputs.CombinedCases);

    /// <summary>The inner document must both claim and pass an allowed level; the outer document cannot vouch for an unreadable attachment.</summary>
    [Test]
    public void AttachmentContentMustPassItsClaimedLevel() =>
        Gen.Select(Gen.OneOf("1B", "2B", "4", "3B", "no-claim", "bad-claim", "bad-pdf", "text"), Gen.Bool, Gen.OneOf(PdfALevel.PdfA2B, PdfALevel.PdfA4))
            .Sample(
                static (kind, atLimit, outer) =>
                {
                    var bytes = kind switch
                    {
                        "1B" => PdfAFixtures.Create(PdfAFixtureLevel.A1B),
                        "2B" => PdfAFixtures.Create(PdfAFixtureLevel.A2B),
                        "4" => PdfAFixtures.Create(PdfAFixtureLevel.A4),
                        "3B" => PdfAFixtures.Create(new(PdfAClaim.Part3, "B")),
                        "no-claim" => StructureDocuments.Build(string.Empty, string.Empty),
                        "bad-claim" => ConversionTestPdf.ClaimedHelveticaText(1, "B"),
                        "bad-pdf" => "%PDF-not a document"u8.ToArray(),
                        _ => "attachment"u8.ToArray(),
                    };
                    using var doc = StructureDocuments.Open(string.Empty, "<< /Type /Filespec /EF << >> >>");
                    var dictionary = StructureDocuments.Dictionary(doc, FileNumber).GetDictionary(KnownName.EF)!;
                    dictionary.Set(KnownName.F, PdfValue.FromStream(new(new(doc.Objects), bytes)));
                    using var budget = FuzzInputs.Budget();
                    var context = new PdfAValidationContext(doc, outer, atLimit ? NestingLimit : 0, budget.Token);
                    PdfAEmbeddedFileRules.Check(context);
                    var early = !atLimit && kind is "1B" or "2B";
                    return (context.FailureOf(PdfARule.EmbeddedFilePdfA12) is null) == early
                        && (context.FailureOf(PdfARule.EmbeddedFilePdfA124) is null) == (early || (!atLimit && kind == "4"));
                },
                iter: FuzzInputs.CombinedCases);
}
