// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks indirect objects at exact byte offsets rather than offsets repaired by a document reader.</summary>
public sealed class PdfAIndirectObjectSyntaxFuzzTests
{
    /// <summary>Two header integers and a keyword are needed before any value can be checked.</summary>
    [Test]
    public void IncompleteHeadersCannotCommitFindings() =>
        Gen.Select(Gen.OneOf("1", "1 ", "1 0", "1 0 ", "1 0 /Name", "1/0 []", "null", "1 [] obj"), Gen.Bool).Sample(static (header, newline) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes((newline ? "\n" : string.Empty) + header), 0, scan.Buffer);
            return !PdfAIndirectObjectSyntax.Check(ref reader, scan, 1) && scan.Findings.Count == 0;
        });

    /// <summary>A bare integer uses the space after the next token. Other values and references require a line ending on both sides of endobj.</summary>
    [Test]
    public void IntegerLookaheadChangesWhichLineEndingIsChecked() =>
        Gen.Select(Gen.OneOf("1", "1 0 R", "1 0 other", "/Name"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (value, header, before, after) =>
        {
            var bytes = Encoding.ASCII.GetBytes($"{(header ? "\n1 0 obj" : "1  0 obj")}\n{value}{(before ? "\n" : " ")}endobj{(after ? "\n" : string.Empty)}");
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var reader = new PdfASyntaxReader(bytes, 0, scan.Buffer);
            var correctEnd = value switch { "1" => after, "1 0 other" => before, _ => before && after };
            return PdfAIndirectObjectSyntax.Check(ref reader, scan, 1) && scan.Findings.Count == (header && correctEnd ? 0 : 1);
        });

    /// <summary>A broken container or an unterminated stream is not a complete object. Missing endobj spacing by itself only creates a finding.</summary>
    [Test]
    public void StreamTerminationIsSeparateFromObjectSpacing() =>
        Gen.OneOf("obj", "obj\n[]\n", "obj\n[]", "obj\n[]\n42", "obj\n<</A >", "obj\n<<>>\nstream\nq", "obj\n<<>>\nstream\nq\nendstream\nendobj\n")
            .Sample(static body =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
                var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes($"\n1 0 {body}"), 0, scan.Buffer);
                var rejected = body.EndsWith('>') || body.EndsWith('q');
                return PdfAIndirectObjectSyntax.Check(ref reader, scan, 1) != rejected;
            });
}
