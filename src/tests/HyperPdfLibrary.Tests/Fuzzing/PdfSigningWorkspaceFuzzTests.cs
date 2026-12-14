// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ownership of reused reservations and object numbers across signing attempts.</summary>
public sealed class PdfSigningWorkspaceFuzzTests
{
    /// <summary>More reservations than fit in the initial shared-pool index.</summary>
    private const int Reservations = 18;

    /// <summary>The number of independent working copies to grow.</summary>
    private const int Samples = 8;

    /// <summary>Growing the reservation index preserves earlier buffers, while disposing the working copy leaves its source readable.</summary>
    [Test]
    public void ReservationsAndObjectNumbersSurviveRetries() =>
        Gen.Byte.Sample(
            static extra =>
            {
                using var source = PdfDocumentReader.Open(TestPdf.Create(1), null);
                using var workspace = PdfSigningWorkspace.Open(source);
                var initial = workspace.Reserve(extra + 1, CancellationToken.None);
                var previous = initial;
                for (var index = 1; index < Reservations; index++)
                {
                    var larger = workspace.Reserve(previous.Buffer.Length + 1, CancellationToken.None);
                    if (larger.Length != previous.Buffer.Length + 1 || larger.Buffer.AsSpan(0, larger.Length).ContainsAnyExcept((byte)0))
                    {
                        return false;
                    }

                    previous = larger;
                }

                var small = workspace.Reserve(1, CancellationToken.None);
                PdfObjectId first;
                using (var attempt = workspace.BeginAttempt("First"))
                {
                    first = attempt.Transaction.Add(PdfValue.FromInteger(extra));
                }

                using (var attempt = workspace.BeginAttempt("Second"))
                {
                    if (attempt.Transaction.Add(PdfValue.FromInteger(0)) != first)
                    {
                        return false;
                    }
                }

                return source.PageCount == 1 && small.Length == 1 && ReferenceEquals(initial.Buffer, small.Buffer);
            },
            iter: Samples);

    /// <summary>Closing the working copy leaves the source open but prevents new reservations.</summary>
    [Test]
    public void CannotReserveAfterClose() =>
        Gen.Byte.Sample(static capacity =>
        {
            using var source = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var workspace = PdfSigningWorkspace.Open(source);
            workspace.Dispose();
            try
            {
                _ = workspace.Reserve(capacity, CancellationToken.None);
                return false;
            }
            catch (ObjectDisposedException)
            {
                return source.PageCount == 1;
            }
        });
}
