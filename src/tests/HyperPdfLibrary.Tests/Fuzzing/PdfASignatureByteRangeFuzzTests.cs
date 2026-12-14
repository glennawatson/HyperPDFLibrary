// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the positions of the signature contents and the end of a signed revision without requiring a signing key.</summary>
public sealed class PdfASignatureByteRangeFuzzTests
{
    /// <summary>The signature is the first extra object.</summary>
    private const int SignatureObject = 4;

    /// <summary>Index of the final entry in the four-entry byte range.</summary>
    private const int LastRangeIndex = 3;

    /// <summary>An unambiguous contents string used to calculate the expected offsets independently.</summary>
    private const string Contents = "<0123456789ABCDEF>";

    /// <summary>Missing objects, incomplete dictionary entries and values other than strings do not supply a signature span.</summary>
    [Test]
    public void OnlyCompleteStringEntriesHaveAByteSpan() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                "false",
                "<< >>",
                "<< /Other [",
                "<< /Contents null >>",
                "<< /Contents -1 >>",
                "<< /Contents 4294967296 >>",
                "<< /Contents 9 0 R >>",
                "<< /Contents (a) >>")),
            Gen.Const(shape.Pick(-1, 0, int.MaxValue)))).Sample(static (body, offset) =>
        {
            using var doc = PdfAXrefSectionsFuzzTests.Open($"1 0 obj {body} endobj");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            return PdfASignatureByteRange.ReadAt(scan, offset, 1, true).HasValue == (offset == 0 && body.Contains("(a)", StringComparison.Ordinal))
                && PdfASignatureByteRange.RevisionEnd(scan, 0) == new PdfARevisionEnd(scan.Source.Length, 0, true)
                && PdfASignatureByteRange.FindMarker("   %%EOF"u8) == "   ".Length;
        });

    /// <summary>A dictionary whose entries end without /Contents has no signature span.</summary>
    [Test]
    public void DictionariesWithoutContentsHaveNoByteSpan() =>
        Gen.Int[0, LastRangeIndex].Sample(static count =>
        {
            var entries = string.Concat(Enumerable.Range(0, count).Select(static i => string.Create(CultureInfo.InvariantCulture, $"/K{i} {i} ")));
            using var doc = PdfAXrefSectionsFuzzTests.Open($"1 0 obj << {entries}>> endobj");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            return PdfASignatureByteRange.ReadAt(scan, 0, 1, true) is null;
        });

    /// <summary>A signature must cover all bytes except its exact string, whether the string is in the dictionary or referred to indirectly.</summary>
    [Test]
    public void ByteRangeCoversExactlyTheTwoSignedSegments() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Int[-1, LastRangeIndex])).Sample(static (indirect, previous, literal, mismatch) =>
        {
            var value = literal ? "(signature bytes)" : Contents;
            var bytes = StructureDocuments.Build("/K 4 0 R", string.Empty, $"<< /Type /Sig /Contents {(indirect ? "5 0 R" : value)} >>", indirect ? value : "null");
            var signedLength = bytes.Length;
            if (previous)
            {
                bytes = [.. bytes, .. "% later revision\n"u8];
            }

            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var start = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(value));
            var end = start + value.Length;
            var signature = StructureDocuments.Dictionary(doc, SignatureObject).Clone();
            long[] expected = [0, start, end, signedLength - end];
            if (mismatch >= 0)
            {
                expected[mismatch]++;
            }

            var range = new PdfArray(doc.Objects);
            foreach (var position in expected)
            {
                range.Add(PdfValue.FromInteger(position));
            }

            signature.Set(KnownName.ByteRange, PdfValue.FromArray(range));
            var layout = new PdfAXrefLayout();
            layout.Sections.Add(new(bytes.AsSpan().IndexOf("xref"u8), false, null, null, null));
            layout.Sections.Add(new(0, false, null, null, null));
            var covered = PdfASignatureByteRange.CoversFile(scan, layout, signature, PdfValue.FromReference(new(SignatureObject, 0)));
            var unlisted = PdfValue.FromReference(new(byte.MaxValue, 0));
            if (covered != (mismatch < 0) || PdfASignatureByteRange.CoversFile(scan, layout, signature, unlisted)
                || PdfASignatureByteRange.CoversFile(scan, layout, signature, PdfValue.FromDictionary(signature)))
            {
                return false;
            }

            range.SetAt(LastRangeIndex, PdfValue.FromInteger(signedLength - end - value.Length));
            return !PdfASignatureByteRange.CoversFile(scan, new(), signature, PdfValue.FromReference(new(SignatureObject, 0)));
        });

    /// <summary>Only a marker outside a stream ends a revision; the following CR, LF or CRLF counts as one line end.</summary>
    [Test]
    public void StreamContentsAreNotRevisionMarkers() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(string.Empty, "\r", "\n", "\r\n")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (eol, stream, tail) =>
        {
            var prefix = stream ? "\nstream\n%%EOF\nendstream\n" : "\nnot a marker %%EOF\n";
            var suffix = $"{prefix}%%EOF{eol}{(tail ? "later" : string.Empty)}";
            var original = StructureDocuments.Build(string.Empty, string.Empty);
            byte[] bytes = [.. original, .. Encoding.ASCII.GetBytes(suffix)];
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var expected = original.Length + prefix.Length + "%%EOF".Length + eol.Length;
            return PdfASignatureByteRange.FindMarker(Encoding.ASCII.GetBytes(suffix)) == prefix.Length
                && PdfASignatureByteRange.RevisionEnd(scan, original.Length) == new PdfARevisionEnd(expected, eol.Length, !tail)
                && PdfASignatureByteRange.RevisionEnd(scan, bytes.Length) == new PdfARevisionEnd(bytes.Length, 0, true);
        });
}
