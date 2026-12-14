// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks incremental updates over unusual files and edits.</summary>
public sealed class PdfIncrementalShapeFuzzTests
{
    /// <summary>The number of generated combinations.</summary>
    private const int Samples = 32;

    /// <summary>The number of generated encrypted files.</summary>
    private const int EncryptedSamples = 16;

    /// <summary>The root is the page tree, numbered after the object edited.</summary>
    private const int LaterRoot = 1;

    /// <summary>The root is a dictionary written in place.</summary>
    private const int DirectRoot = 2;

    /// <summary>The page tree's object number in the encrypted file.</summary>
    private const int PagesObject = 2;

    /// <summary>Every overload writes the same update, and it starts on its own line.</summary>
    /// <param name="cancellationToken">Cancels the saves.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OverloadsWriteTheSameUpdate(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Int).SampleAsync(
            async (lineEnd, value) =>
            {
                var file = TestPdf.Create(1);
                var source = lineEnd ? file : file.AsSpan().TrimEnd((byte)'\n').ToArray();
                using var store = StoreOpening.Open(source, null);
                _ = StoreEditing.Add(store, PdfValue.FromInteger(value));
                var expected = PdfIncrementalWriter.Save(store);
                await using var output = new MemoryStream();
                PdfIncrementalWriter.Save(store, output);
                await using var awaited = new MemoryStream();
                await PdfIncrementalWriter.SaveAsync(store, awaited, cancellationToken);
                await Assert.That(output.ToArray().AsSpan().SequenceEqual(expected)).IsTrue();
                await Assert.That(awaited.ToArray().AsSpan().SequenceEqual(expected)).IsTrue();
                await Assert.That(expected[source.Length - (lineEnd ? 1 : 0)]).IsEqualTo((byte)'\n');
                await Assert.That(Reopened(expected)).IsEqualTo(1);
            },
            iter: Samples);

    /// <summary>A change to the trailer alone writes a section with no objects.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task TrailerOnlyChangesWriteNoObjects() =>
        Gen.Bool.SampleAsync(
            static async streams =>
            {
                var file = TestPdf.Create(1);
                if (streams)
                {
                    using var classic = PdfDocumentReader.Open(file, null);
                    file = PdfCompactWriter.Save(classic.Objects, PdfCompactOptions.Default);
                }

                using var store = StoreOpening.Open(file, null);
                using (var edit = StoreTransactions.BeginTransaction(store, "Forget"))
                {
                    edit.SetTrailerEntry(KnownName.Info, default);
                    edit.Commit();
                }

                var saved = PdfIncrementalWriter.Save(store);
                var update = Encoding.Latin1.GetString(saved.AsSpan(file.Length));
                await Assert.That(update).IsNotEmpty();
                await Assert.That(update).DoesNotContain("/Info");
                await Assert.That(Reopened(saved)).IsEqualTo(1);
            },
            iter: Samples);

    /// <summary>A file that needed repair is written whole, without its old cross-reference and object streams.</summary>
    [Test]
    public void RepairedFilesAreWrittenWhole() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (streams, deferred) =>
            {
                var file = TestPdf.Create(1);
                if (streams)
                {
                    using var classic = PdfDocumentReader.Open(file, null);
                    file = PdfCompactWriter.Save(classic.Objects, PdfCompactOptions.Default);
                }

                var marker = file.AsSpan().LastIndexOf("startxref"u8);
                byte[] broken = [.. file.AsSpan(0, marker), .. "startxref\n1\n%%EOF\n"u8];
                using PdfByteSource source = deferred ? new PdfPrefetcherFuzzTests.DeferredSource(broken) : new MemoryPdfByteSource(broken);
                using var store = StoreOpening.Open(source, false, default);
                var saved = PdfIncrementalWriter.Save(store);
                var text = Encoding.Latin1.GetString(saved.AsSpan(broken.Length));
                return store.WasRepaired && !text.Contains("/ObjStm", StringComparison.Ordinal) && Reopened(saved) == 1;
            },
            iter: Samples);

    /// <summary>An encrypted file that does not declare its cipher has its catalog written again, in number order.</summary>
    [Test]
    public void UndeclaredCiphersRewriteTheCatalog() =>
        Gen.Select(Gen.Enum<AesGcmLayout>(), Gen.Int[0, DirectRoot]).Sample(
            static (layout, root) =>
            {
                using var store = StoreOpening.Open(AesGcmPdf.Create(layout, false), AesGcmPdf.UserPassword);
                using (var edit = StoreTransactions.BeginTransaction(store, "Move the catalog"))
                {
                    if (root == LaterRoot)
                    {
                        // Any dictionary can be named as the root; this one is numbered after the object edited below.
                        edit.SetTrailerEntry(KnownName.Root, PdfValue.FromReference(new(PagesObject, 0)));
                    }
                    else if (root == DirectRoot)
                    {
                        edit.SetTrailerEntry(KnownName.Root, PdfValue.FromDictionary(store.Catalog.Clone()));
                    }

                    edit.Replace(new(1, 0), PdfValue.FromDictionary(store.Catalog.Clone()));
                    edit.Commit();
                }

                var saved = PdfIncrementalWriter.Save(store);
                var update = $"\n{Encoding.Latin1.GetString(saved.AsSpan(AesGcmPdf.Create(layout, false).Length))}";
                var first = update.IndexOf("\n1 0 obj", StringComparison.Ordinal);
                var second = update.IndexOf("\n2 0 obj", StringComparison.Ordinal);
                return first >= 0 && (root == LaterRoot ? second > first : second < 0);
            },
            iter: EncryptedSamples);

    /// <summary>A file too large to hold in one array cannot be signed in memory.</summary>
    [Test]
    public void SigningAHugeFileIsRefused() =>
        Gen.Long[1, int.MaxValue].Sample(
            static beyond =>
            {
                using var source = new PaddedSource(TestPdf.Create(1), Array.MaxLength + beyond);
                using var store = StoreOpening.Open(source, false, default);
                try
                {
                    _ = PdfIncrementalWriter.BuildSigningFile(store, null, out _, CancellationToken.None);
                    return false;
                }
                catch (PdfException exception)
                {
                    return exception.Error == PdfError.File;
                }
            },
            iter: Samples);

    /// <summary>Reopens a saved file and counts its pages.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The page count.</returns>
    private static int Reopened(byte[] file)
    {
        using var document = PdfDocumentReader.Open(file, null);
        return document.PageCount;
    }

    /// <summary>A file with a huge run of zeros before its closing cross-reference pointer, held without the zeros.</summary>
    /// <param name="head">The real file.</param>
    /// <param name="total">The length to report.</param>
    private sealed class PaddedSource(byte[] head, long total) : PdfByteSource
    {
        /// <summary>The closing lines, repeated at the far end.</summary>
        private readonly byte[] _tail = head.AsSpan(head.AsSpan().LastIndexOf("startxref"u8)).ToArray();

        /// <inheritdoc/>
        public override long Length => total;

        /// <inheritdoc/>
        private protected override int ReadCore(long offset, Span<byte> destination)
        {
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = ByteOf(offset + i);
            }

            return destination.Length;
        }

        /// <inheritdoc/>
        private protected override PdfByteLease LeaseCore(long offset, int length)
        {
            var bytes = new byte[length];
            _ = ReadCore(offset, bytes);
            return new(bytes);
        }

        /// <summary>Gets one byte of the padded file.</summary>
        /// <param name="position">The position.</param>
        /// <returns>The byte.</returns>
        private byte ByteOf(long position)
        {
            if (position < head.Length)
            {
                return head[(int)position];
            }

            var tail = position - (total - _tail.Length);
            return tail < 0 ? (byte)' ' : _tail[(int)tail];
        }
    }
}
