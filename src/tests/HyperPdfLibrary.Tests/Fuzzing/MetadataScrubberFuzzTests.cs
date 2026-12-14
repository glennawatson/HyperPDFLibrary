// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that scrubbed metadata disappears from the live catalog and trailer, and that rollback restores it.</summary>
public sealed class MetadataScrubberFuzzTests
{
    /// <summary>The number of metadata combinations sampled.</summary>
    private const int Samples = 32;

    /// <summary>Scrubbing and rollback affect only metadata that exists in the sample.</summary>
    [Test]
    public void ScrubbingCanBeRolledBack() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (metadata, info) =>
            {
                using var document = StructureDocuments.Open(metadata ? "/Metadata 4 0 R" : string.Empty, "<< /Type /Metadata /Subtype /XML /Length 0 >>\nstream\n\nendstream");
                var store = document.Objects;
                if (info)
                {
                    using var setup = StoreTransactions.BeginTransaction(store, "Add document information");
                    setup.SetTrailerEntry(KnownName.Info, PdfValue.FromReference(setup.Add(PdfValue.FromDictionary(new(store)))));
                    setup.Commit();
                }

                using var transaction = StoreTransactions.BeginTransaction(store, "Scrub document metadata");
                MetadataScrubber.Scrub(store, transaction);
                var scrubbed = !store.Catalog.ContainsKey(KnownName.Metadata) && !store.Trailer.ContainsKey(KnownName.Info);
                transaction.Rollback();
                return scrubbed && store.Catalog.ContainsKey(KnownName.Metadata) == metadata && store.Trailer.ContainsKey(KnownName.Info) == info;
            },
            iter: Samples);
}
