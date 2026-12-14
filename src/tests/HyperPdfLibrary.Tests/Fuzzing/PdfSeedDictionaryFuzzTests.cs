// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads generated signature field seed value dictionaries.</summary>
public sealed class PdfSeedDictionaryFuzzTests
{
    /// <summary>The number of generated dictionaries.</summary>
    private const int Samples = 2000;

    /// <summary>The most entries in one dictionary.</summary>
    private const int MostEntries = 6;

    /// <summary>Every seed value entry, with values of the right and wrong shapes.</summary>
    private static readonly string[] Entries =
    [
        "/Ff 511", "/Filter /Adobe.PPKLite", "/Filter 1", "/V 2",
        "/SubFilter [/adbe.pkcs7.detached /ETSI.CAdES.detached /adbe.x509.rsa_sha1 1]", "/SubFilter []", "/SubFilter 1",
        "/DigestMethod [/SHA256 /SHA512]", "/Reasons [(one) (two)]", "/Reasons []",
        "/MDP << /P 2 >>", "/MDP << >>", "/MDP 1",
        "/TimeStamp << /URL (http://timestamps.example.test) /Ff 1 >>", "/TimeStamp << /URL () >>", "/TimeStamp << >>",
        "/AddRevInfo true", "/LockDocument /true", "/LockDocument /false", "/LockDocument /auto", "/LockDocument 1",
        "/AppearanceFilter (look)",
        "/Cert << /Ff 1 /Subject [(a)] /Issuer [(b)] /OID [(1.2.3)] /KeyUsage [(1XXXXXXXX)] /SubjectDN [<< /CN (x) /O (y) >> << >> 1] >>",
        "/Cert << >>", "/Cert 1",
    ];

    /// <summary>A dictionary is read the same way however its entries are combined.</summary>
    [Test]
    public void GeneratedDictionariesAreRead() =>
        Gen.Int[0, Entries.Length - 1].Array[0, MostEntries].Sample(Reads, iter: Samples);

    /// <summary>There are no seed values without a dictionary, and only the Adobe handler is supported.</summary>
    [Test]
    public void MissingDictionariesHaveNoSeedValues() =>
        Gen.OneOf(Gen.String, Gen.Const("Adobe.PPKLite")).Sample(static handler =>
            PdfSeedValueReader.Read(null, new()) is null && PdfSeedValueReader.IsSupportedHandler(handler) == (handler == "Adobe.PPKLite"));

    /// <summary>Reads one dictionary.</summary>
    /// <param name="picked">The entries it has.</param>
    /// <returns><see langword="true"/> when the values are consistent with the entries.</returns>
    private static bool Reads(int[] picked)
    {
        var body = string.Join(' ', picked.Select(static index => Entries[index]));
        using var store = new PdfObjectStore(new MemoryPdfByteSource(Encoding.ASCII.GetBytes($"<< {body} >>")), true, new());
        var seed = PdfSeedValueReader.Read(StoreParsing.ParseValueAt(store, 0).AsDictionary(), store.Names);
        return seed is not null
            && seed.SubFilters.Length <= MostEntries
            && seed.DigestMethods.Length <= MostEntries
            && (body.Contains("/LockDocument", StringComparison.Ordinal) || seed.LockDocument == PdfSeedLockDocument.Auto)
            && (body.Contains("/TimeStamp", StringComparison.Ordinal) || seed.TimestampUrl is null);
    }
}
