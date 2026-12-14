// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that PDF/UA-1 note identifiers are unique by their original bytes, including identifiers on other tag types.</summary>
public sealed class AccessibilityNoteIdentifiersFuzzTests
{
    /// <summary>A name or missing value is not a byte-string ID. Hex and literal spellings of the same bytes collide.</summary>
    [Test]
    public void NotesShareTheIdentifierSpaceOfEveryTag() =>
        Gen.Select(Gen.OneOf(string.Empty, "/ID /x", "/ID (x)", "/ID (y)"), Gen.Bool, Gen.Bool).Sample(static (id, duplicate, otherNote) =>
        {
            using var doc = StructureDocuments.Open(
                "/StructTreeRoot << /K 4 0 R >>",
                "<< /Type /StructElem /S /Document /K [5 0 R 6 0 R] >>",
                $"<< /Type /StructElem /S /Note /P 4 0 R {id} /K 0 >>",
                $"<< /Type /StructElem /S /{(otherNote ? "Note" : "Span")} /P 4 0 R /ID {(duplicate ? "<78>" : "(z)")} >>");
            using var budget = FuzzInputs.Budget();
            var pools = new ScratchPools();
            var findings = AccessibilityFindingCollection.Rent(pools);
            var counts = AccessibilityNoteIdentifiers.Rent(pools);
            AccessibilityNoteIdentifiers.Check(new(PdfStructureTree.Load(doc)!, null, 1, findings, pools, null, null, null, null, counts, string.Empty, false, budget.Token));
            var actual = findings.Counts[(int)PdfAccessibilityCode.NoteIdentifierInvalid];
            AccessibilityFindingCollection.Release(pools, findings);
            var collides = id == "/ID (x)" && duplicate;
            return actual == (id is "" or "/ID /x" || collides ? 1 : 0) + (otherNote && collides ? 1 : 0);
        });
}
