// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks post-signing permission decisions for combined changes and hierarchical field names.</summary>
public sealed class PdfMdpEvaluatorFuzzTests
{
    /// <summary>Permission applies to every changed kind, and the tightest nonempty document permission wins.</summary>
    [Test]
    public void EveryChangeMustBeAllowed() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Byte).Sample(static (flags, listed, number) =>
        {
            const PdfModificationKinds Unrestricted = PdfModificationKinds.Pages | PdfModificationKinds.Other;
            const PdfModificationKinds Sign = PdfModificationKinds.Signature | PdfModificationKinds.Metadata;
            const PdfModificationKinds Any = Unrestricted | Sign | PdfModificationKinds.Annotation | PdfModificationKinds.FormFill | PdfModificationKinds.SecurityStore;
            var changes = (PdfModificationKinds)flags & Any;
            foreach (var certification in Enum.GetValues<PdfMdpPermission>())
            {
                foreach (var restriction in Enum.GetValues<PdfMdpPermission>())
                {
                    List<PdfFieldLock> locks = [new(PdfFieldLockAction.Include, ["A"], restriction)];
                    var effective = new[] { certification, restriction }.Where(static p => p != PdfMdpPermission.None).DefaultIfEmpty().Min();
                    var permitted = effective switch
                    {
                        PdfMdpPermission.None => Any,
                        PdfMdpPermission.NoChanges => PdfModificationKinds.SecurityStore,
                        PdfMdpPermission.FormFillAndSign => Sign | PdfModificationKinds.FormFill | PdfModificationKinds.SecurityStore,
                        _ => Any & ~Unrestricted,
                    };
                    if (listed)
                    {
                        permitted &= ~PdfModificationKinds.FormFill;
                    }

                    var change = new PdfObjectChange(number, changes, listed ? "A.B" : "AB", false);
                    if (PdfMdpEvaluator.Effective(certification, locks) != effective || PdfMdpEvaluator.IsPermitted(change, effective, locks) != ((changes & ~permitted) == 0))
                    {
                        return false;
                    }
                }
            }

            return true;
        });
}
