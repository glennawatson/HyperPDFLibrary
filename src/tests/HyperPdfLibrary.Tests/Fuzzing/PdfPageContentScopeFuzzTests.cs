// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ownership and invalidation of decoded page bytes across nested and reused scopes.</summary>
public sealed class PdfPageContentScopeFuzzTests
{
    /// <summary>Only a live scope for the current revision may serve its retained page buffer.</summary>
    [Test]
    public void ScopeRetainsOnlyItsOwnRevision() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (size, empty, invalidate) =>
        {
            var content = empty ? string.Empty : $"q {size} w Q";
            var bytes = Encoding.ASCII.GetBytes(content);
            var pdf = new RenderTestPdf(1, 1) { Content = content };
            using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var page = PdfDocumentPages.GetPage(document, 0);
            if (PdfPageContentScope.TryLease(document, page, CancellationToken.None, out _))
            {
                return false;
            }

            using (var outside = PdfPageContentScope.Lease(document, page, CancellationToken.None))
            {
                if (!outside.Owns || !outside.Content.SequenceEqual(bytes))
                {
                    return false;
                }
            }

            using (PdfPageContentScope.Begin(document))
            {
                using var first = PdfPageContentScope.Lease(document, page, CancellationToken.None);
                using (PdfPageContentScope.Begin(document))
                {
                    if (!PdfPageContentScope.TryLease(document, page, CancellationToken.None, out var nested))
                    {
                        return false;
                    }

                    using (nested)
                    {
                        if (first.Owns || nested.Owns || !ReferenceEquals(first.Array, nested.Array) || !nested.Content.SequenceEqual(bytes))
                        {
                            return false;
                        }
                    }
                }

                if (invalidate)
                {
                    PdfDocumentEditing.InvalidateCaches(document);
                }

                using var later = PdfPageContentScope.Lease(document, page, CancellationToken.None);
                if (later.Owns != invalidate || !later.Content.SequenceEqual(bytes))
                {
                    return false;
                }
            }

            using var reopened = PdfPageContentScope.Begin(document);
            using var fresh = PdfPageContentScope.Lease(document, page, CancellationToken.None);
            return !fresh.Owns && fresh.Content.SequenceEqual(bytes) && fresh.Length == bytes.Length;
        });
}
