// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Robustness;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that declared page groups match the actual cross-reference positions rather than just their lengths.</summary>
public sealed class PdfLinearizationValidityFuzzTests
{
    /// <summary>The digits an offset is written with.</summary>
    private const int OffsetDigits = 10;

    /// <summary>The largest digit.</summary>
    private const int LastDigit = 9;

    /// <summary>A misplaced object fails at either end of the interval; free entries have no file position to check.</summary>
    [Test]
    public void GroupsAreCheckedAgainstTheLiveCrossReferenceEntries() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (streams, before, gap) =>
        {
            using var doc = PdfDocumentReader.Open(LinearizedDocuments.Create(streams), null);
            using var budget = FuzzInputs.Budget();
            var info = PdfDocumentLinearization.GetInfo(doc)!;
            var ranges = PdfLinearizationHints.GetPageRanges(doc, budget.Token)!;
            var first = ranges[info.FirstPageIndex];
            var next = first.FirstObjectNumber + 1;
            var fileOffset = before ? first.Offset - 1 - gap : first.Offset + first.Length + gap;
            doc.Objects.XrefState.Set(next, XrefEntryType.InFile, fileOffset, 0);
            var failed = !PdfLinearizationValidity.TryCheck(doc, info, ranges, budget.Token, out var reason, out var offset);
            doc.Objects.XrefState.Set(next, XrefEntryType.Free, 0, 0);
            return failed && offset == first.Offset && reason.Contains("outside", StringComparison.Ordinal)
                && PdfLinearizationValidity.TryCheck(doc, info, ranges, budget.Token, out _, out _);
        });

    /// <summary>The full document check reports a header whose main cross-reference offset is wrong, and no linearization fault otherwise.</summary>
    [Test]
    public void TheDocumentCheckReportsAWrongHeaderOffset() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Int[1, LastDigit])).Sample(static (streams, wrong, shift) =>
        {
            var bytes = LinearizedDocuments.Create(streams);
            if (wrong)
            {
                // The offset is written with ten digits. Changing the tens digit moves it past any white space a reader allows.
                var at = bytes.AsSpan().IndexOf("/T "u8) + "/T ".Length + OffsetDigits - 1 - 1;
                bytes[at] = (byte)('0' + (((bytes[at] - '0') + shift) % (LastDigit + 1)));
            }

            using var doc = PdfDocumentReader.Open(bytes, null);
            var faults = PdfDocumentCheck.Check(doc, PdfCheckOptions.Default).Faults;
            return faults.Any(static fault => fault.Code == PdfDiagnosticCode.BadLinearization) == wrong;
        });

    /// <summary>A wrong page number, dictionary position, section end or cross-reference entry identifies the faulty offset.</summary>
    [Test]
    public void MismatchedHeaderPositionsReportTheFirstFault() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (streams, wrongPage) =>
        {
            using var doc = PdfDocumentReader.Open(LinearizedDocuments.Create(streams), null);
            using var budget = FuzzInputs.Budget();
            var info = PdfDocumentLinearization.GetInfo(doc)!;
            var ranges = PdfLinearizationHints.GetPageRanges(doc, budget.Token)!;
            var first = ranges[0];
            var offset = wrongPage ? 0 : first.Offset;
            var badXref = info with { MainXrefOffset = offset };
            var badEnd = info with { FirstPageEndOffset = info.FirstPageEndOffset + 1 };
            if (PdfLinearizationValidity.TryCheck(doc, badXref, ranges, budget.Token, out _, out var actual) || actual != offset
                || PdfLinearizationValidity.TryCheck(doc, badEnd, ranges, budget.Token, out _, out actual) || actual != badEnd.FirstPageEndOffset
                || PdfLinearizationValidity.TryCheck(doc, info, [], budget.Token, out _, out _))
            {
                return false;
            }

            var next = ranges[1];
            ranges[1] = wrongPage ? next with { FirstObjectNumber = next.FirstObjectNumber + 1 } : next with { Offset = next.Offset + 1 };
            return !PdfLinearizationValidity.TryCheck(doc, info, ranges, budget.Token, out _, out actual) && actual == next.Offset;
        });
}
