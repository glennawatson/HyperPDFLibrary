// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the outcome when an old reader completes after a newer revision is cached.</summary>
public sealed class PdfDocumentCachesFuzzTests
{
    /// <summary>Late results stay private. Readers of one revision share the first result where requested.</summary>
    [Test]
    public void LateReadersCannotEvictNewerValues() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (first, number) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var stale = PdfDocumentCaches.Revision(doc);
            PdfDocumentEditing.InvalidateCaches(doc);
            var current = PdfDocumentCaches.Revision(doc);
            byte[]? slot = null;
            byte[] recent = [number];
            byte[] late = [];
            var written = PdfDocumentCaches.PublishFirst(doc, ref slot, recent, current);
            var read = first ? PdfDocumentCaches.PublishFirst(doc, ref slot, late, stale) : PdfDocumentCaches.Publish(doc, ref slot, late, stale);
            if (!ReferenceEquals(late, read) || !ReferenceEquals(slot, recent) || !ReferenceEquals(written, recent))
            {
                return false;
            }

            var same = PdfDocumentCaches.PublishFirst(doc, ref slot, late, current);
            var replaced = PdfDocumentCaches.Publish(doc, ref slot, late, current);
            return ReferenceEquals(same, recent) && ReferenceEquals(replaced, late) && ReferenceEquals(slot, late);
        });
}
