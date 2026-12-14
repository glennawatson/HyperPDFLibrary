// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the transfer settings permitted in a graphics state used by PDF/X.</summary>
public sealed class PdfXContentRulesFuzzTests
{
    /// <summary>TR is forbidden regardless of its value. TR2 permits only an absent value or the Default name.</summary>
    [Test]
    public void TransferCurveMustBeDefaultOrAbsent() =>
        Gen.Select(Gen.Bool, Gen.OneOf("null", "/Default", "/Identity", "[]")).Sample(static (transfer, replacement) =>
        {
            using var doc = StructureDocuments.Open($"/TR2 {replacement} {(transfer ? "/TR /Default" : string.Empty)}");
            return PdfXContentRules.CheckTransferCurves(doc, [doc.Catalog]).Passed == (!transfer && replacement is "null" or "/Default");
        });
}
