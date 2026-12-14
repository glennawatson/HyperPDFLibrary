// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that conversion preserves attachment bytes and applies the target edition's attachment policy.</summary>
public sealed class PdfAConversionAttachmentsFuzzTests
{
    /// <summary>The object containing the stream data.</summary>
    private const int DataObject = 5;

    /// <summary>The number of entries in the existing association array.</summary>
    private const int ExistingCount = 2;

    /// <summary>Missing attachments are a problem only when the target requires them.</summary>
    [Test]
    public void EmptyFileListsRespectTheTarget() =>
        Gen.Enum<PdfALevel>().Sample(static level =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, level, [], budget.Token);
            PdfAConversionAttachments.Apply(session);
            return session.HasProblems == (level == PdfALevel.PdfA4F) && session.GetChanges().Length == 0;
        });

    /// <summary>Each attachment keeps its bytes and existing names. Only levels that can carry arbitrary data can accept it.</summary>
    [Test]
    public void EmbeddedTextKeepsItsNamesAndBytes() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (level, fileName, unicodeName, typed, associated) =>
        {
            var names = $"{(fileName ? "/F (plain.txt)" : string.Empty)} {(unicodeName ? "/UF (other.txt)" : string.Empty)}";
            var spec = $"<< /Type /Filespec {names} /EF << /F 5 0 R /Other 6 0 R /Ignored false >> {(typed ? "/AFRelationship /Source" : string.Empty)} >>";
            var stream = $"<< /Length 1 {(typed ? "/Subtype /text#2Fplain" : string.Empty)} >>\nstream\nx\nendstream";
            using var doc = StructureDocuments.Open(associated ? "/AF [null 4 0 R]" : "/K 4 0 R", spec, stream, "true");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, level, [], budget.Token);
            PdfAConversionAttachments.Apply(session);
            var part = session.Part;
            var blocked = part < PdfAClaim.Part3 || level == PdfALevel.PdfA4;
            if (session.HasProblems != blocked)
            {
                return false;
            }

            var file = StructureDocuments.Dictionary(doc, DataObject - 1);
            var data = StoreReading.GetObject(session.Store, new(DataObject, 0)).AsStream()!;
            var content = data.DecodeToArray(budget.Token);
            if (!content.AsSpan().SequenceEqual("x"u8))
            {
                return false;
            }

            if (part == PdfAClaim.Part1)
            {
                return file.ContainsKey(KnownName.F) == fileName && file.ContainsKey(KnownName.UF) == unicodeName;
            }

            var fallback = fileName ? "plain.txt" : "attachment";
            if (unicodeName)
            {
                fallback = "other.txt";
            }

            var mime = session.Store.Names.GetString(data.Dictionary.GetName(KnownName.Subtype));
            var relationships = session.Store.Catalog.GetArray(KnownName.AF);
            var added = part == PdfAClaim.Part3 ? 1 : 0;
            return file.GetText(KnownName.F) == (fileName ? "plain.txt" : fallback) && file.GetText(KnownName.UF) == fallback
                && (part < PdfAClaim.Part3 || mime == (typed || fileName || unicodeName ? "text/plain" : "application/octet-stream"))
                && file.ContainsKey(session.Store.Names.Intern("AFRelationship"u8)) == (typed || part >= PdfAClaim.Part3)
                && (relationships?.Count ?? 0) == (associated ? ExistingCount : added);
        });

    /// <summary>A direct file specification cannot be associated by reference in PDF/A-3 or verified as PDF/A in part 2.</summary>
    [Test]
    public void DirectSpecificationsAreNeverSilentlyDiscarded() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.Bool).Sample(static (level, nested) =>
        {
            const string direct = "<< /Type /Filespec /EF true >>";
            using var doc = StructureDocuments.Open(nested ? $"/K [true [{direct}]]" : $"/K {direct}");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, level, [], budget.Token);
            PdfAConversionAttachments.Apply(session);
            return session.Store.Catalog.ContainsKey(KnownName.K) && session.HasProblems == (level is not (PdfALevel.PdfA4F or PdfALevel.PdfA4E));
        });
}
