// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks associated files across page, annotation, resource and structure dictionaries.</summary>
public sealed class PdfDocumentAssociatedFilesFuzzTests
{
    /// <summary>Checks file identity, metadata and traversal limits against a shared, cyclic structure tree.</summary>
    [Test]
    public void FilesAreReportedOnceWithTheirFirstOwner() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (unicode, tree, suffix) =>
        {
            var name = $"source{suffix}.txt";
            var embedded = unicode ? "/UF" : "/F";
            var catalog = tree ? "/StructTreeRoot 6 0 R" : string.Empty;
            var bytes = MiniPdf.Build(
                $"<< /Type /Catalog /Pages 2 0 R {catalog} /AF [4 0 R null] >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /AF 4 0 R /Annots [null << /AF [<< /F (note) >>] >>] /Resources << /XObject << /Bad 1 /X 8 0 R >> >> >>",
                $"<< /Type /Filespec /F ({name}) /Desc (source) /AFRelationship /Source /EF << {embedded} 5 0 R >> >>",
                MiniPdf.Stream("/Subtype /text#2Fplain", "data"),
                "<< /Type /StructTreeRoot /K 7 0 R >>",
                "<< /Type /StructElem /K [6 0 R << /Type /OBJR >> << /Type /MCR >> 0] /AF << >> >>",
                MiniPdf.Stream("/Type /XObject /Subtype /Form /AF << /F (form) >>", string.Empty));
            using var doc = PdfDocumentReader.Open(bytes, null);
            var all = PdfDocumentAssociatedFiles.GetAllAssociatedFiles(doc);
            var source = PdfDocumentAssociatedFiles.GetAssociatedFiles(doc).Single();
            var page = PdfDocumentAssociatedFiles.GetAssociatedFiles(doc, PdfDocumentPages.GetPage(doc, 0)).Single();
            var fromTree = new List<PdfAssociatedFile>();
            PdfDocumentAssociatedFiles.AddStructureFiles(doc, fromTree, 1);
            return fromTree.Count == 0 && source.Name == name && source.Relationship == "Source"
                && source.Description == "source" && source.MimeType == "text/plain" && source.Data!.DecodeToArray().AsSpan().SequenceEqual("data"u8)
                && page.PageIndex == 0 && page.Owner == PdfAssociatedOwner.Page && ReferenceEquals(source.Specification, page.Specification)
                && all.Count(static f => f.Owner == PdfAssociatedOwner.Document) == 1 && all.All(static f => f.Owner != PdfAssociatedOwner.Page)
                && all.Single(static f => f.Owner == PdfAssociatedOwner.Annotation).Name == "note"
                && all.Single(static f => f.Owner == PdfAssociatedOwner.XObject).Name == "form"
                && all.Any(static f => f.Owner == PdfAssociatedOwner.StructureElement && f.Name.Length == 0 && f.Relationship == "Unspecified") == tree;
        });
}
