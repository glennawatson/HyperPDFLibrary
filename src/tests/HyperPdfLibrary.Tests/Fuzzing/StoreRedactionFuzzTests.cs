// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that incremental saving is refused once a redaction has been applied.</summary>
public sealed class StoreRedactionFuzzTests
{
    /// <summary>Marking the store is idempotent and clearing ordinary edits cannot undo the saving restriction.</summary>
    [Test]
    public void ApplyingRedactionsPermanentlyRequiresACompactSave() =>
        Gen.Bool.Sample(static repeat =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            StoreRedaction.ThrowIfCompactSaveRequired(store);
            if (StoreRedaction.RequiresCompactSave(store))
            {
                return false;
            }

            StoreRedaction.RequireCompactSave(store);
            if (repeat)
            {
                StoreEditing.ClearEdits(store);
                StoreRedaction.RequireCompactSave(store);
            }

            try
            {
                StoreRedaction.ThrowIfCompactSaveRequired(store);
                return false;
            }
            catch (InvalidOperationException)
            {
                return StoreRedaction.RequiresCompactSave(store);
            }
        });
}
