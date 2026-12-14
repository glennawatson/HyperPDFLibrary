// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks state diagnostics at their offsets in a generated sequence of drawing operations.</summary>
public sealed class ContentCheckerFuzzTests
{
    /// <summary>Compatibility sections ignore unknown operators; unmatched restores and unfinished text remain faults.</summary>
    [Test]
    public void DiagnosticsMatchTheOperatorState() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (compatibility, save, close, number) =>
        {
            var operations = $"{(save ? "q" : "n")} Q {(compatibility ? "BX" : "EX")} unrecognized EX BT {(close ? "ET" : string.Empty)}";
            var faults = new List<PdfDiagnostic>();
            ContentChecker.Scan(Encoding.ASCII.GetBytes(operations), new(), number, faults);
            var expected = (save ? 0 : 1) + (compatibility ? 0 : 1) + (close ? 0 : 1);
            return faults.Count == expected && faults.TrueForAll(fault => fault.Code == PdfDiagnosticCode.BadContentStream && fault.ObjectNumber == number)
                && (close || faults[^1].Offset == operations.Length);
        });
}
