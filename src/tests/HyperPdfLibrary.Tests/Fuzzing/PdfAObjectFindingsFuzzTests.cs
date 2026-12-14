// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the PDF/A syntax collector counts numeric limits and UTF-8 string lengths.</summary>
public sealed class PdfAObjectFindingsFuzzTests
{
    /// <summary>Copying numeric findings leaves string rules behind. Non-ASCII strings are measured in UTF-16 units rather than bytes.</summary>
    [Test]
    public void NumericCopiesExcludeStringFindings() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(-double.MaxValue, -double.Epsilon, 0, double.Epsilon, double.MaxValue), Gen.OneOf(1, short.MaxValue, ushort.MaxValue + 1))
            .Sample(static (numbersOnly, unicode, value, count) =>
            {
                var source = new PdfAObjectFindings();
                source.CheckInteger(long.MinValue);
                source.CheckReal(value);
                source.CheckString(Encoding.UTF8.GetBytes(new string(unicode ? 'ä' : 'a', count)));
                var target = new PdfAObjectFindings();
                source.CopyTo(target, 0, source.Count, numbersOnly);
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                target.Commit(context, null);
                var huge = Math.Abs(value) > float.MaxValue;
                return context.FailureOf(PdfARule.IntegerRange) is not null && (context.FailureOf(PdfARule.RealRange) is not null) == huge
                    && (context.FailureOf(PdfARule.RealRangePdfA1) is not null) == huge && (context.FailureOf(PdfARule.RealMagnitude) is not null) == double.IsSubnormal(value)
                    && (context.FailureOf(PdfARule.StringLength) is not null) == (!numbersOnly && count > short.MaxValue);
            });
}
