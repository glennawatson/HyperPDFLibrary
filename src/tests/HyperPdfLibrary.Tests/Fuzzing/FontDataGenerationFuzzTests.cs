// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Net;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Generation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Fonts;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks generated font resources using in-memory downloads and a private cache directory.</summary>
public sealed class FontDataGenerationFuzzTests
{
    /// <summary>The child resource used for inherited codespaces.</summary>
    private const string Child = "Child";

    /// <summary>The parent resource name as stored in the binary map.</summary>
    private const string Parent = "P";

    /// <summary>Loading a child caches its parent, keeps inherited codespaces and maps the child's code to the generated CID.</summary>
    /// <param name="cancellationToken">Cancels generation and cache reads.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task ParentsArePackedAndCached(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(async (value, vertical) =>
    {
        const byte Mask = 0x7F;
        var cid = (byte)(value & Mask);
        byte[] child = [vertical ? (byte)1 : (byte)0, 0xE1, 1, (byte)'P', 0x40, 1, value, cid];
        byte[] parent = [0, 0, 1, 0, 0x81, 0x7F];
        using var cache = new FontDataTestCache();
        using var handler = new FontDownloadHandler(Response(child), Response(parent), Response(parent));
        var resources = new PdfFontResources(PdfFontDataMode.OnDemand, handler) { CacheDirectory = cache.DirectoryPath };
        try
        {
            var collection = Collections.All[0];
            var maps = new Dictionary<string, BinaryCMapData>(StringComparer.Ordinal);
            await FontDataGeneration.ReadMapAsync(resources, Child, collection, maps, cache.DirectoryPath, cancellationToken);
            var persisted = await File.ReadAllBytesAsync(Path.Combine(cache.DirectoryPath, "CMaps", $"{Parent}.bin"), cancellationToken);
            var loadedParent = PredefinedCMaps.Find(resources, "P"u8);
            if (loadedParent is null || !ReferenceEquals(loadedParent, PredefinedCMaps.Find(resources, "P"u8)))
            {
                return false;
            }

            var loadedChild = PredefinedCMaps.Parse(resources, PackedTables.PackCMap(maps, Child, collection, cancellationToken));
            var standalone = await FontDataGeneration.CMapAsync(resources, Parent, collection, cancellationToken);
            return loadedChild.Map.ReadCode([value], out var code) == 1 && code == value && loadedChild.Map.ToCid(code) == cid
                && loadedChild.Map.IsVertical == vertical && Inflate(standalone).AsSpan().SequenceEqual(Inflate(persisted));
        }
        finally
        {
            resources.CloseDownloadClient();
        }
    });

    /// <summary>The first request downloads a named predefined map, while subsequent reads use its generated CID mappings.</summary>
    /// <param name="cancellationToken">Cancels resource generation.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PredefinedMapIsGeneratedOnce(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        const string name = "90ms-RKSJ-H";
        var cid = (byte)(seed & 0x7F);
        byte[] packed = [0, 0x40, 1, (byte)'A', cid];
        using var cache = new FontDataTestCache();
        using var handler = new FontDownloadHandler(Response(packed));
        var resources = new PdfFontResources(PdfFontDataMode.OnDemand, handler) { CacheDirectory = cache.DirectoryPath };
        try
        {
            await PredefinedCMaps.EnsureAsync(resources, name, cancellationToken);
            using var store = FixTestHelpers.Store();
            var descendant = new PdfDictionary(store);
            var font = new PdfDictionary(store);
            font.Add(KnownName.Encoding, PdfValue.FromName(store.Names.Intern(name)));
            font.Add(KnownName.DescendantFonts, FixTestHelpers.Array(store, PdfValue.FromDictionary(descendant)));
            var collection = await FontDataPrefetcher.PrepareEncodingAsync(resources, font, descendant, cancellationToken);
            return collection == CjkScript.Japanese && CompositeFontLoader.Load(font, resources, cancellationToken) is not null
                && PredefinedCMaps.Find(resources, "90ms-RKSJ-H"u8)?.Map.ToCid('A') == cid && handler.Attempts == 1;
        }
        finally
        {
            resources.CloseDownloadClient();
        }
    });

    /// <summary>Explicit Unicode entries survive generation while missing CIDs take the inverse map's value.</summary>
    /// <param name="cancellationToken">Cancels generation.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task UnicodeCombinesExplicitAndInverseResources(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.OneOf(Collections.All)).SampleAsync(async (value, collection) =>
    {
        const int ExplicitCid = 2;
        byte[] unicode = [0, 0x81, 1, 0, ExplicitCid, 1, value];
        byte[] inverse = [0, 0x40, 1, (byte)'A', 1];
        using var cache = new FontDataTestCache();
        using var handler = new FontDownloadHandler(Response(unicode), Response(inverse));
        var resources = new PdfFontResources(PdfFontDataMode.OnDemand, handler) { CacheDirectory = cache.DirectoryPath };
        try
        {
            var script = (CjkScript)collection.Script;
            var missing = CidToUnicodeTable.Get(resources, script);
            await CidToUnicodeTable.EnsureAsync(resources, script, cancellationToken);
            var decoded = CidToUnicodeTable.Get(resources, script);
            await CidToUnicodeTable.EnsureAsync(resources, script, cancellationToken);
            return missing?.Lookup(1) == 0 && decoded?.Lookup(1) == 'A' && decoded.Lookup(ExplicitCid) == byte.MaxValue + 1 + value
                && ReferenceEquals(decoded, CidToUnicodeTable.Get(resources, script)) && handler.Attempts == sizeof(ushort)
                && FontDataGeneration.FindCollection(collection.UnicodeTable) == collection && FontDataGeneration.FindCollection(collection.CMaps[0]) == collection
                && FontDataGeneration.FindCollection(string.Empty) is null;
        }
        finally
        {
            resources.CloseDownloadClient();
        }
    });

    /// <summary>Rejects cycles, excessive depth and path segments before downloading another map.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task InvalidParentsDoNotDownload(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        using var handler = new FontDownloadHandler();
        using var cache = new FontDataTestCache();
        var resources = new PdfFontResources(PdfFontDataMode.OnDemand, handler);
        var maps = new Dictionary<string, BinaryCMapData>(StringComparer.Ordinal) { [Child] = default };
        foreach (var name in new[] { Child, $"bad/{seed}", $"bad\\{seed}", $"bad.{seed}", Parent })
        {
            if (name == Parent)
            {
                const int MaxDepth = 16;
                for (var i = 0; i < MaxDepth; i++)
                {
                    maps.Add($"Map{i}", default);
                }
            }

            try
            {
                await FontDataGeneration.ReadMapAsync(resources, name, Collections.All[0], maps, cache.DirectoryPath, cancellationToken);
                return false;
            }
            catch (InvalidDataException)
            {
                // This parent cannot be appended to the current inheritance chain.
            }
        }

        return handler.Attempts == 0;
    });

    /// <summary>Makes an owned successful response.</summary>
    /// <param name="bytes">The CMap bytes.</param>
    /// <returns>The response that owns the content.</returns>
    private static HttpResponseMessage Response(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    /// <summary>Decompresses a generated table independently of the font pack writer.</summary>
    /// <param name="bytes">The compressed table.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] Inflate(byte[] bytes)
    {
        using var source = new MemoryStream(bytes);
        using var decoder = new ZLibStream(source, CompressionMode.Decompress);
        using var output = new MemoryStream();
        decoder.CopyTo(output);
        return output.ToArray();
    }
}
