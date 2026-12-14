// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field locks at exact and partial component boundaries.</summary>
public sealed class PdfFieldLockFuzzTests
{
    /// <summary>A listed field includes its descendants but excludes unrelated fields with a similar spelling.</summary>
    [Test]
    public void LockMatchesWholeNameComponents() =>
        Gen.Byte.Sample(static suffix =>
        {
            var parent = $"Row{suffix}";
            foreach (var action in Enum.GetValues<PdfFieldLockAction>())
            {
                var fieldLock = new PdfFieldLock(action, ["Unused", parent], PdfMdpPermission.None);
                foreach (var name in new[] { null, string.Empty, parent, $"{parent}.X", $"{parent}X", "Other.Y", "other.Grandchild" })
                {
                    var matches = name?.Split('.')[0] == parent;
                    var expected = name is not null && (action == PdfFieldLockAction.All
                        || (action == PdfFieldLockAction.Include && matches) || (action == PdfFieldLockAction.Exclude && !matches));
                    if (fieldLock.Locks(name) != expected)
                    {
                        return false;
                    }
                }
            }

            return true;
        });
}
