// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the image data, resource inheritance and transaction history of normalization.</summary>
public sealed class PdfContentNormaliserFuzzTests
{
    /// <summary>The generated page's indirect object number.</summary>
    private const int PageNumber = 3;

    /// <summary>The widest generated image row, and the most stray bytes after it.</summary>
    private const int ImageWidth = 8;

    /// <summary>The image always has exactly two samples.</summary>
    private const int ImageBytes = 2;

    /// <summary>Content this far apart lies in different cached pages of a stream source.</summary>
    private const int PaddingBytes = 200_000;

    /// <summary>The number of generated cancellations, each on a large file.</summary>
    private const int CancellationSamples = 8;

    /// <summary>The catalog every generated file starts with.</summary>
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>A page with no contents.</summary>
    private const string BarePage = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>";

    /// <summary>The label of an outer transaction.</summary>
    private const string Label = "Normalize";

    /// <summary>A moved image keeps its data and never replaces an existing resource. Undo restores the original content array.</summary>
    [Test]
    public void NormalisingIsIdempotentAndUndoable() =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (sample, coalesce, extract, smallLimit, outer) =>
        {
            var file = MiniPdf.Build(
                Catalog,
                "<< /Type /Pages /Count 1 /Kids [3 0 R] /Resources << /XObject << /HyperInlineImage1 6 0 R >> >> >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Contents [4 0 R 5 0 R] >>",
                MiniPdf.Stream(string.Empty, "q"),
                MiniPdf.Stream(string.Empty, $"BI /W 2 /H 1 /BPC 8 /CS /G ID {sample}{sample} EI Q"),
                "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] >>");
            using var store = StoreOpening.Open(file, null);
            using var joined = outer ? StoreTransactions.BeginTransaction(store, Label) : null;
            var flags = coalesce ? PdfContentNormalisation.CoalesceContents : PdfContentNormalisation.None;
            flags |= extract ? PdfContentNormalisation.ExternaliseInlineImages : PdfContentNormalisation.None;
            var options = PdfCompactOptions.Classic with { Normalisation = flags, InlineImageThreshold = smallLimit ? 1 : 0 };
            var moved = smallLimit && extract;
            var changed = PdfContentNormaliser.Apply(store, options, CancellationToken.None);
            var second = PdfContentNormaliser.Apply(store, options, CancellationToken.None);
            if (joined is not null)
            {
                if (((joined.Kinds & PdfChangeKinds.PageChanges) != 0) != (changed != 0))
                {
                    return false;
                }

                joined.Commit();
            }

            return second == 0 && changed == (coalesce || moved ? 1 : 0) && CheckPage(store, moved, sample, changed);
        });

    /// <summary>An unfiltered image followed by stray bytes before EI is moved with only the bytes its size needs.</summary>
    [Test]
    public void StrayBytesAfterAnImageAreNotMovedWithIt() =>
        Gen.Select(Gen.Int[2, ImageWidth], Gen.Int[1, ImageWidth]).Sample(static (width, stray) =>
        {
            var samples = new string('a', width);
            var content = $"BI /W {width} /H 1 /BPC 8 /CS /G ID {samples}{new string('x', stray)} EI";
            var file = MiniPdf.Build(
                Catalog,
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Contents 4 0 R >>",
                MiniPdf.Stream(string.Empty, content));
            using var store = StoreOpening.Open(file, null);
            var options = PdfCompactOptions.Classic with { Normalisation = PdfContentNormalisation.ExternaliseInlineImages, InlineImageThreshold = 1 };
            var changed = PdfContentNormaliser.Apply(store, options, CancellationToken.None);
            var page = StoreReading.GetObject(store, new(PageNumber, 0)).AsDictionary()!;
            var image = page.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.XObject)!.GetStream(store.Names.Intern("HyperInlineImage1"u8))!;
            return changed == 1 && image.DecodeToArray().AsSpan().SequenceEqual(Encoding.ASCII.GetBytes(samples));
        });

    /// <summary>A cancellation noticed while a later page is read rolls back an owned transaction, and leaves a joined one to its owner.</summary>
    [Test]
    public void CancellationRollsBackTheWholePass() =>
        Gen.Select(Gen.Bool, Gen.Int[PaddingBytes, PaddingBytes + PaddingBytes]).Sample(
            static (outer, padding) =>
            {
                using var cancellation = new CancellationTokenSource();
                using var stream = new CancellingStream(BuildSpread(padding), cancellation);
                using var source = new StreamPdfByteSource(stream, PaddingBytes, false);
                using var store = StoreOpening.Open(source, false, default);
                _ = StoreReading.GetObject(store, new(PageNumber, 0));
                using var joined = outer ? StoreTransactions.BeginTransaction(store, Label) : null;
                var options = PdfCompactOptions.Classic with { Normalisation = PdfContentNormalisation.CoalesceContents };
                stream.Armed = true;
                try
                {
                    _ = PdfContentNormaliser.Apply(store, options, cancellation.Token);
                    return false;
                }
                catch (OperationCanceledException)
                {
                    var page = StoreReading.GetObject(store, new(PageNumber, 0)).AsDictionary()!;
                    return joined?.IsOpen ?? page.GetArray(KnownName.Contents) is not null;
                }
            },
            iter: CancellationSamples);

    /// <summary>A pass that joins an open transaction and finds nothing to change declares no change.</summary>
    [Test]
    public void APassWithNothingToDoDeclaresNothing() =>
        Gen.Bool.Sample(static outer =>
        {
            var file = MiniPdf.Build(
                Catalog,
                "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
                BarePage,
                "5 0 R",
                BarePage);
            using var store = StoreOpening.Open(file, null);
            using var joined = outer ? StoreTransactions.BeginTransaction(store, Label) : null;
            var options = PdfCompactOptions.Classic with { Normalisation = PdfContentNormalisation.CoalesceContents | PdfContentNormalisation.ExternaliseInlineImages };
            var changed = PdfContentNormaliser.Apply(store, options, CancellationToken.None);
            return changed == 0 && (joined is null || joined.Kinds == PdfChangeKinds.None) && StoreTransactions.GetHistory(store).UndoCount == 0;
        });

    /// <summary>Builds two pages with contents to join, the second page's content far from the first's and from the end.</summary>
    /// <param name="padding">The bytes on each side of it.</param>
    /// <returns>The file.</returns>
    private static byte[] BuildSpread(int padding) => MiniPdf.Build(
        Catalog,
        "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Contents [5 0 R 6 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Contents [8 0 R 8 0 R] >>",
        MiniPdf.Stream(string.Empty, "q"),
        MiniPdf.Stream(string.Empty, "Q"),
        MiniPdf.Stream(string.Empty, new(' ', padding)),
        MiniPdf.Stream(string.Empty, "n"),
        MiniPdf.Stream(string.Empty, new(' ', padding)));

    /// <summary>Checks the new image's stream and the page's contents before and after undo.</summary>
    /// <param name="store">The normalized document.</param>
    /// <param name="moved">Whether the image should move.</param>
    /// <param name="sample">The two pixel values.</param>
    /// <param name="changed">The number of changes expected in the edit history.</param>
    /// <returns>Whether the image and page are intact.</returns>
    private static bool CheckPage(PdfObjectStore store, bool moved, char sample, int changed)
    {
        var id = new PdfObjectId(PageNumber, 0);
        var page = StoreReading.GetObject(store, id).AsDictionary()!;
        var images = page.GetDictionary(KnownName.Resources)?.GetDictionary(KnownName.XObject);
        var history = StoreTransactions.GetHistory(store);
        if (history.UndoCount != changed || (page.GetStream(KnownName.Contents) is not null) != (changed != 0))
        {
            return false;
        }

        if (moved)
        {
            var data = images!.GetStream(store.Names.Intern("HyperInlineImage2"))!.DecodeToArray();
            if (!data.AsSpan().SequenceEqual(Encoding.ASCII.GetBytes(new string(sample, ImageBytes))))
            {
                return false;
            }
        }

        if (changed != 0)
        {
            _ = history.Undo();
        }

        return StoreReading.GetObject(store, id).AsDictionary()!.GetArray(KnownName.Contents)!.Count == ImageBytes;
    }

    /// <summary>A file in memory that cancels a token on the first read after it is armed.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="cancellation">The source to cancel.</param>
    private sealed class CancellingStream(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        /// <summary>Gets or sets a value indicating whether the next read cancels.</summary>
        internal bool Armed { get; set; }

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer)
        {
            CancelWhenArmed();
            return base.Read(buffer);
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            CancelWhenArmed();
            return base.Read(buffer, offset, count);
        }

        /// <summary>Cancels when armed.</summary>
        private void CancelWhenArmed()
        {
            if (Armed)
            {
                cancellation.Cancel();
            }
        }
    }
}
