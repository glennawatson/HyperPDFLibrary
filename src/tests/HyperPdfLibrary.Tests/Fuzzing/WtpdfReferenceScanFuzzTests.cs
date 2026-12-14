// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which tags must name a target, and whether a child can supply that target.</summary>
public sealed class WtpdfReferenceScanFuzzTests
{
    /// <summary>Only TOCI can take the reference from a child. A list only needs a target when it continues a prior list.</summary>
    [Test]
    public void ReferenceRequirementsDistinguishSelfAndChild() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (self, child, continued, id) =>
        {
            var item = new PdfStructureElement(new(null), new(id + 1, 0), null);
            var reference = new PdfStructureElement(new(null), default, item);
            item.Attributes = PdfStructureAttributes.None with { ContinuedFromValue = continued ? PdfValue.FromString([id]) : default };
            if (self)
            {
                item.Dictionary.Set(KnownName.Ref, PdfValue.FromArray(new(null)));
            }

            if (child)
            {
                reference.Dictionary.Set(KnownName.Ref, PdfValue.FromArray(new(null)));
            }

            item.AddKid(new(PdfStructureKidKind.MarkedContent, null, 0, id, default, default));
            item.AddKid(new(PdfStructureKidKind.Element, reference, 0, -1, default, default));
            var findings = new List<PdfWtpdfFinding>();
            WtpdfReferenceScan.CheckTocItem(item, findings);
            WtpdfReferenceScan.CheckNote(item, findings);
            WtpdfReferenceScan.CheckContinuedList(item, findings);
            return findings.Exists(static row => row.Clause == "8.2.5.8") == !(self || child) && findings.Exists(static row => row.Clause == "8.2.5.14.1") == !self
                && findings.Exists(static row => row.Clause == "8.2.5.25") == (continued && !self) && findings.TrueForAll(row => row.ElementNumber == item.Id.Number);
        });
}
