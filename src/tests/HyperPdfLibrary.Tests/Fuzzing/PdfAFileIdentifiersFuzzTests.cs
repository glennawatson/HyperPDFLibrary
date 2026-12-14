// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which trailer supplies the file identifier when checking a linearized or incrementally updated PDF.</summary>
public sealed class PdfAFileIdentifiersFuzzTests
{
    /// <summary>The fixed-width placeholder makes the length invariant under substitution.</summary>
    private const string Placeholder = "0000000000";

    /// <summary>For a linearized file the final trailer may omit the identifier. Otherwise the first trailer must contain exactly those bytes.</summary>
    [Test]
    public void LinearizedIdentifierComparisonChecksPresenceAndContent() =>
        Gen.Byte.Sample(static value =>
        {
            var bytes = StructureDocuments.Build($"/Linearized 1 /L {Placeholder}", string.Empty);
            var position = bytes.AsSpan().IndexOf("0000000000"u8);
            _ = System.Text.Encoding.ASCII.GetBytes(bytes.Length.ToString("D10", CultureInfo.InvariantCulture), bytes.AsSpan(position, Placeholder.Length));
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            byte[]?[] identifiers = [null, [], [value]];
            foreach (var first in identifiers)
            {
                foreach (var last in identifiers)
                {
                    using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA1B, budget.Token));
                    var layout = new PdfAXrefLayout();
                    layout.Sections.Add(new(0, false, null, null, first));
                    layout.Sections.Add(new(1, false, null, null, last));
                    PdfAFileIdentifiers.Check(scan, layout);
                    var expected = last is null || ReferenceEquals(first, last);
                    if ((scan.Context.FailureOf(PdfARule.LinearizedFirstIdMatchesLast) is null) != expected)
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>A missing section supplies no identifier. Without a complete object header only the latest trailer matters.</summary>
    [Test]
    public void HeaderFragmentsCannotSelectAnEarlierTrailer() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("obj", "1 obj", "1 q obj", "% no objects")),
            Gen.Const(shape.Flag()))).Sample(static (header, sections) =>
        {
            using var doc = PdfAXrefSectionsFuzzTests.Open(header);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA1B, budget.Token));
            var layout = new PdfAXrefLayout();
            if (sections)
            {
                layout.Sections.Add(new(0, false, null, null, [1]));
                layout.Sections.Add(new(1, false, null, null, null));
            }

            PdfAFileIdentifiers.Check(scan, layout);
            return (scan.Context.FailureOf(PdfARule.FileIdentifierPdfA1) is not null) == sections;
        });

    /// <summary>Only a linearization dictionary with the correct file length and an early endobj makes the first trailer authoritative.</summary>
    [Test]
    public void LinearizationChangesWhichIdentifierIsRequired() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("valid", "absent", "wrong", "zero", "long")),
            Gen.Const(shape.Pick(-1, 0, 1)),
            Gen.Const(shape.Pick(-1, 0, 1)),
            Gen.Const(shape.Flag()))).Sample(static (kind, firstId, lastId, firstPageFirst) =>
        {
            var marker = kind == "absent" ? string.Empty : "/Linearized 1";
            var extra = kind == "long" ? new string(' ', FuzzInputs.MaximumBytes) : string.Empty;
            var pdf = StructureDocuments.Build($"{marker} /L {Placeholder} {extra}", string.Empty);
            var position = pdf.AsSpan().IndexOf("0000000000"u8);
            var length = (kind == "zero" ? 0 : pdf.Length).ToString("D10", CultureInfo.InvariantCulture);
            if (kind == "wrong")
            {
                length = (pdf.Length + 1).ToString("D10", CultureInfo.InvariantCulture);
            }

            _ = System.Text.Encoding.ASCII.GetBytes(length, pdf.AsSpan(position, Placeholder.Length));
            using var doc = PdfDocumentReader.Open(pdf, null);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA1B, budget.Token));
            var layout = new PdfAXrefLayout();
            var earlier = new PdfAXrefSection(0, false, null, null, Id(firstId));
            var later = new PdfAXrefSection(1, false, null, null, Id(lastId));
            layout.Sections.Add(firstPageFirst ? earlier : later);
            layout.Sections.Add(firstPageFirst ? later : earlier);
            PdfAFileIdentifiers.Check(scan, layout);
            var linearized = kind == "valid" && firstPageFirst;
            var selected = linearized ? firstId : lastId;
            return (scan.Context.FailureOf(PdfARule.FileIdentifierPdfA1) is null) == (selected >= 0)
                && (scan.Context.FailureOf(PdfARule.FileIdentifier) is null) == (selected > 0)
                && (scan.Context.FailureOf(PdfARule.LinearizedFirstIdMatchesLast) is null) == (!linearized || lastId < 0 || firstId == lastId);
        });

    /// <summary>Produces absent, empty and nonempty identifiers.</summary>
    /// <param name="kind">The identifier kind.</param>
    /// <returns>The bytes as read from the trailer.</returns>
    private static byte[]? Id(int kind) => kind switch { -1 => null, 0 => [], _ => [1] };
}
