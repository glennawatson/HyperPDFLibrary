// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks removal and undo for scripts and annotations, including actions shared between several objects.</summary>
public sealed class PdfDocumentSanitizerFuzzTests
{
    /// <summary>The number of script locations: catalog, open action, page trigger, and link.</summary>
    private const int Locations = 4;

    /// <summary>The remaining link's annotation index after comments are removed.</summary>
    private const int Link = 0;

    /// <summary>Removing an action from one dictionary must not mutate its old value or an indirect trigger dictionary shared with another owner.</summary>
    [Test]
    public void UndoRestoresScriptAndAnnotationObjects() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (scripts, comments, attachments, indirect) =>
        {
            const string action = "<< /S /JavaScript /JS (greet) >>";
            const string link = $"<< /Subtype /Link /A {action} >>";
            var annotations = $"[{(indirect ? "6 0 R" : link)} << /Subtype /FileAttachment >> << /Subtype /Text >> 0]";
            using var doc = StructureDocuments.OpenPage(
                $"/OpenAction {action} /AA 4 0 R /PieceInfo << >> /AF []",
                $"/AA 4 0 R /Annots {(indirect ? "5 0 R" : annotations)} /PieceInfo << >>",
                $"<< /O {action} /C << /S /Named /N /Print >> >>",
                annotations,
                link);
            var original = PdfDocumentPages.GetPage(doc, 0).Dictionary;
            var options = new PdfSanitizeOptions(indirect, scripts, attachments, comments);
            var report = PdfDocumentSanitizer.Sanitize(doc, options);
            var page = PdfDocumentPages.GetPage(doc, 0).Dictionary;
            var array = page.GetArray(KnownName.Annots)!;
            var removedFiles = attachments ? 1 : 0;
            if (report.Comments != (comments ? 1 + 1 - removedFiles : 0) || report.Attachments != removedFiles || report.Scripts != (scripts ? Locations : 0) || report.MetadataCleared != indirect
                || doc.Catalog.ContainsKey(KnownName.OpenAction) == scripts || page.GetDictionary(KnownName.AA)!.ContainsKey(KnownName.O) == scripts
                || array.GetDictionary(Link)!.ContainsKey(KnownName.A) == scripts || page.ContainsKey(KnownName.PieceInfo) == indirect)
            {
                return false;
            }

            if (!PdfDocumentEditing.Undo(doc))
            {
                return false;
            }

            var restored = PdfDocumentPages.GetPage(doc, 0).Dictionary;
            return doc.Catalog.ContainsKey(KnownName.OpenAction) && restored.GetDictionary(KnownName.AA)!.ContainsKey(KnownName.O)
                && restored.GetArray(KnownName.Annots)!.Count == original.GetArray(KnownName.Annots)!.Count
                && restored.GetArray(KnownName.Annots)!.GetDictionary(Link)!.ContainsKey(KnownName.A) && restored.ContainsKey(KnownName.PieceInfo);
        });
}
