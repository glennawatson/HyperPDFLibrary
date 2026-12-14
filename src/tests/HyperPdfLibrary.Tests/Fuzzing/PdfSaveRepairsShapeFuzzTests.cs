// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the repairs a save makes to damaged page trees, page boxes and catalogs.</summary>
public sealed class PdfSaveRepairsShapeFuzzTests
{
    /// <summary>The number of generated trees.</summary>
    private const int Samples = 300;

    /// <summary>The number of generated encrypted files.</summary>
    private const int EncryptedSamples = 8;

    /// <summary>The number of pages in every generated file.</summary>
    private const int PageCount = 2;

    /// <summary>The ways a save reads the damaged tree.</summary>
    private const int Writers = 3;

    /// <summary>The page box entries: none, sound, swapped, empty and not numbers.</summary>
    private static readonly string[] Boxes = [string.Empty, "[0 0 10 10]", "[10 10 0 0]", "[0 0 0 0]", "(box)"];

    /// <summary>How the page tree is damaged.</summary>
    private enum Tree
    {
        /// <summary>A sound tree.</summary>
        Sound = 0,

        /// <summary>A root that lists no pages.</summary>
        Empty = 1,

        /// <summary>A root that lists no pages, in a file without page objects.</summary>
        EmptyWithoutPages = 2,

        /// <summary>No page tree at all.</summary>
        Missing = 3,

        /// <summary>A root that is only a reference to the tree.</summary>
        Indirect = 4,
    }

    /// <summary>A save keeps every page it can find, and writing the result again changes nothing about the count.</summary>
    [Test]
    public void SavesRepairTheTree() =>
        Gen.Select(Gen.Enum<Tree>(), Gen.Int[0, Boxes.Length - 1], Gen.Int[0, Boxes.Length - 1], Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (tree, media, crop, inherited, incremental, streamed) =>
            {
                var file = Build(tree, Boxes[media], Boxes[crop], inherited, streamed);
                using var store = StoreOpening.Open(file, null);
                _ = StoreEditing.Add(store, PdfValue.FromInteger(1));
                if (incremental)
                {
                    var updated = PdfIncrementalWriter.Save(store);
                    using var reread = StoreOpening.Open(updated, null);
                    return reread.Size > 1;
                }

                var saved = PdfCompactWriter.Save(store, PdfCompactOptions.Classic);
                using var reopened = StoreOpening.Open(saved, null);
                var pages = reopened.Catalog.GetDictionary(KnownName.Pages);
                var expected = tree is Tree.EmptyWithoutPages or Tree.Indirect ? 0 : PageCount;
                return tree == Tree.Indirect || (pages?.GetInt32(KnownName.Count) ?? 0) == expected;
            },
            iter: Samples);

    /// <summary>A catalog that lost its PDF MAC declaration has it written again.</summary>
    [Test]
    public void LostMacDeclarationsAreRestored() =>
        Gen.Bool.Sample(
            static incremental =>
            {
                var file = MacPdf.Create(MacProtection.Standard(false, MacProtection.MacRequired), MacToken.Sha256, true);
                using var store = StoreOpening.Open(file, AesGcmPdf.UserPassword);
                var catalog = store.Catalog.Clone();
                _ = catalog.Remove(store.Names.Intern("Extensions"u8));
                StoreEditing.Replace(store, new(1, 0), PdfValue.FromDictionary(catalog));
                var saved = incremental ? PdfIncrementalWriter.Save(store) : PdfCompactWriter.Save(store, PdfCompactOptions.Classic);
                using var reopened = StoreOpening.Open(saved, AesGcmPdf.UserPassword);
                return PdfMacExtension.IsDeclared(reopened.Catalog, reopened.Names);
            },
            iter: EncryptedSamples);

    /// <summary>A source that fails while the tree is read lets the failure through.</summary>
    [Test]
    public void ReadFailuresReachTheCaller() =>
        Gen.Bool.Sample(
            static allowNewObject =>
            {
                using var source = new FailingSource(Build(Tree.Sound, Boxes[0], Boxes[0], false, false));
                using var store = StoreOpening.Open(source, false, default);
                _ = StoreEditing.Add(store, PdfValue.FromInteger(1));
                source.Fail = true;
                try
                {
                    using var repairs = new PdfSaveRepairs(store, allowNewObject);
                    return false;
                }
                catch (IOException)
                {
                    return true;
                }
            },
            iter: EncryptedSamples);

    /// <summary>Builds a two page file with a damaged tree.</summary>
    /// <param name="tree">The damage.</param>
    /// <param name="media">The pages' media box entry.</param>
    /// <param name="crop">The pages' crop box entry.</param>
    /// <param name="inherited">Whether the pages' resources come from a parent outside the tree.</param>
    /// <param name="streamed">Whether the catalog and pages are written as streams.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Tree tree, string media, string crop, bool inherited, bool streamed)
    {
        var catalog = tree switch
        {
            Tree.Missing => "<< /Type /Catalog >>",
            Tree.Indirect => "<< /Type /Catalog /Pages 7 0 R >>",
            _ => "<< /Type /Catalog /Pages 2 0 R >>",
        };
        var root = tree is Tree.Sound or Tree.Indirect ? "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>" : "<< /Type /Pages /Kids [] >>";
        var boxes = string.Create(CultureInfo.InvariantCulture, $"{Entry("/MediaBox", media)}{Entry("/CropBox", crop)}");
        var page = tree == Tree.EmptyWithoutPages ? "<< /Kind /Note >>" : $"<< /Type /Page /Parent 5 0 R{boxes} >>";
        var resources = inherited ? " /Resources << >>" : string.Empty;
        if (streamed)
        {
            catalog = Streamed(catalog);
            page = Streamed(page);
        }

        return MiniPdf.Build(
            catalog,
            root,
            page,
            page,
            "<< /Type /Template /Parent 6 0 R >>",
            $"<< /Type /Template /Rotate 90{resources} >>",
            "2 0 R");
    }

    /// <summary>Writes an entry, or nothing for an empty value.</summary>
    /// <param name="name">The entry's name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The entry.</returns>
    private static string Entry(string name, string value) => value.Length == 0 ? string.Empty : $" {name} {value}";

    /// <summary>Rewrites a dictionary object as a stream with the same entries, which no page tree object may be.</summary>
    /// <param name="dictionary">The dictionary's text.</param>
    /// <returns>The stream object's text.</returns>
    private static string Streamed(string dictionary) => MiniPdf.Stream(dictionary["<<".Length..^">>".Length], "x");

    /// <summary>A file that can stop answering reads.</summary>
    /// <param name="bytes">The file.</param>
    private sealed class FailingSource(byte[] bytes) : PdfByteSource
    {
        /// <inheritdoc/>
        public override long Length => bytes.Length;

        /// <summary>Gets or sets a value indicating whether reads now fail.</summary>
        internal bool Fail { get; set; }

        /// <inheritdoc/>
        private protected override int ReadCore(long offset, Span<byte> destination)
        {
            ThrowIfFailing();
            bytes.AsSpan((int)offset, destination.Length).CopyTo(destination);
            return destination.Length;
        }

        /// <inheritdoc/>
        private protected override PdfByteLease LeaseCore(long offset, int length)
        {
            ThrowIfFailing();
            return new(bytes.AsSpan((int)offset, length).ToArray());
        }

        /// <summary>Fails when the file has stopped answering.</summary>
        /// <exception cref="IOException">The file has stopped answering.</exception>
        private void ThrowIfFailing()
        {
            if (Fail)
            {
                throw new IOException("The file has gone.");
            }
        }
    }
}
