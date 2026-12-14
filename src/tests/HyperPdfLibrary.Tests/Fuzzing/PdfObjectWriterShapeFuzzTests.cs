// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that values and streams written again, encrypted or not, read back as they were.</summary>
public sealed class PdfObjectWriterShapeFuzzTests
{
    /// <summary>The number of generated encrypted files.</summary>
    private const int Samples = 24;

    /// <summary>The longest generated stream.</summary>
    private const int MaxData = 64;

    /// <summary>Levels of arrays beyond the writer's limit.</summary>
    private const int TooDeep = PdfLimits.MaxNesting + 2;

    /// <summary>The password of the generated files.</summary>
    private static readonly string Password = TestPasswords.Create();

    /// <summary>The names of the streams added to each file.</summary>
    private static readonly string[] Names = ["Plain", "Brotli", "Metadata", "Filtered", "Parameters", "Named", "Custom", "Identity", "Chain"];

    /// <summary>The streams that name a crypt filter.</summary>
    private static readonly string[] CryptNames = ["Named", "Custom", "Identity", "Chain"];

    /// <summary>Streams keep their data through an encrypted save, a second save that keeps the keys, and a direct copy.</summary>
    [Test]
    public void EncryptedStreamsReadBack() =>
        Gen.Select(Gen.Enum<PdfEncryptionAlgorithm>(), Gen.Bool, Gen.Byte.Array[1, MaxData]).Sample(
            static (algorithm, clearMetadata, data) =>
            {
                var options = PdfCompactOptions.Classic with
                {
                    Encryption = new() { Algorithm = algorithm, UserPassword = Password, EncryptMetadata = !clearMetadata },
                };
                var encrypted = Build(data, options);
                using var store = StoreOpening.Open(encrypted, Password);
                using var again = StoreOpening.Open(PdfCompactWriter.Save(store, PdfCompactOptions.Classic), Password);
                var changedFile = PdfCompactWriter.Save(store, options);
                using var changed = StoreOpening.Open(changedFile, Password);
                var decrypted = PdfCompactWriter.Save(store, PdfCompactOptions.Classic with { RemoveEncryption = true });
                using var removed = StoreOpening.Open(decrypted, null);
                var dropped = decrypted.AsSpan().IndexOf("/Crypt"u8) < 0 && changedFile.AsSpan().IndexOf("/MyCF"u8) < 0;
                return dropped && Holds(store, data) && Holds(again, data) && Holds(changed, data) && Holds(removed, data);
            },
            iter: Samples);

    /// <summary>A stream copied under its own or another object number, by its own or another document's keys, is written.</summary>
    [Test]
    public void EncryptedStreamsCopyUnderAnyNumber() =>
        Gen.Select(Gen.Enum<PdfEncryptionAlgorithm>(), Gen.Bool, Gen.Bool, Gen.Byte.Array[1, MaxData]).Sample(
            static (algorithm, sameNumber, foreign, data) =>
            {
                var options = PdfCompactOptions.Classic with { Encryption = new() { Algorithm = algorithm, UserPassword = Password } };
                var file = Build(data, options);
                using var store = StoreOpening.Open(file, Password);
                using var other = StoreOpening.Open(Build(data, options), Password);
                var stream = store.Catalog.GetStream(store.Names.Intern("Plain"u8))!;
                var id = sameNumber ? stream.Id : new(stream.Id.Number + 1, 0);
                var writer = new PdfObjectWriter(store.Names, foreign ? other.Security : store.Security);
                try
                {
                    writer.WriteIndirectObject(id, PdfValue.FromStream(stream));
                    writer.WriteValue(PdfValue.FromString(data), id);
                    writer.WriteIndirectObject(id, PdfValue.FromStream(stream), false);

                    // A stream marked encrypted that belongs to no document has no keys, so its bytes are taken as plain.
                    writer.WriteIndirectObject(id, PdfValue.FromStream(new(new PdfDictionary(null), data, 0, data.Length, id, true)));
                    return writer.Length > data.Length && writer.ToArray().Length == writer.Length;
                }
                finally
                {
                    writer.Dispose();
                }
            },
            iter: Samples);

    /// <summary>A stream cannot be written inside another value, and a value that contains itself is refused.</summary>
    [Test]
    public void UnwritableValuesAreRefused() =>
        Gen.Bool.Sample(static dictionaries =>
        {
            var names = new PdfNameTable();
            var deep = PdfValue.FromInteger(0);
            for (var i = 0; i < TooDeep; i++)
            {
                if (dictionaries)
                {
                    var holder = new PdfDictionary(null, 1);
                    holder.Set(KnownName.Kids, deep);
                    deep = PdfValue.FromDictionary(holder);
                }
                else
                {
                    deep = PdfValue.FromArray(new(null, [deep]));
                }
            }

            var nested = PdfValue.FromArray(new(null, [PdfValue.FromStream(new(new(null), []))]));
            return Refuses(names, deep) && Refuses(names, nested);
        });

    /// <summary>Gets whether writing a value fails as a format error.</summary>
    /// <param name="names">The names.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether it was refused.</returns>
    private static bool Refuses(PdfNameTable names, PdfValue value)
    {
        var writer = new PdfObjectWriter(names);
        try
        {
            writer.WriteValue(value);
            return false;
        }
        catch (PdfException exception)
        {
            return exception.Error == PdfError.Format;
        }
        finally
        {
            writer.Dispose();
        }
    }

    /// <summary>Builds an encrypted file whose catalog holds one stream of each kind.</summary>
    /// <param name="data">The plain bytes of every stream.</param>
    /// <param name="options">How to encrypt.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(byte[] data, in PdfCompactOptions options)
    {
        using var store = StoreOpening.Open(TestPdf.Create(1), null);
        var catalog = store.Catalog.Clone();
        foreach (var name in Names)
        {
            var dictionary = new PdfDictionary(store, 0);
            var stored = data;
            if (name == Names[1])
            {
                dictionary.Set(KnownName.Filter, PdfValue.FromName(store.Names.Intern("BrotliDecode"u8)));
                stored = Compress(data);
            }
            else if (Array.IndexOf(CryptNames, name) >= 0)
            {
                stored = SetCryptFilter(dictionary, name, data);
            }
            else if (name == Names[2] || name == Names[3] || name == Names[4])
            {
                dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Metadata));
                if (name == Names[3])
                {
                    dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.ASCIIHexDecode));
                    stored = System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(data));
                }
                else if (name == Names[4])
                {
                    dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(new(store, 0)));
                }
            }

            var id = StoreEditing.Add(store, PdfValue.FromStream(new(dictionary, stored)));
            catalog.Set(store.Names.Intern(System.Text.Encoding.ASCII.GetBytes(name)), PdfValue.FromReference(id));
        }

        StoreEditing.Replace(store, store.Trailer.GetRaw(KnownName.Root).AsReference(), PdfValue.FromDictionary(catalog));
        return PdfCompactWriter.Save(store, options);
    }

    /// <summary>Gives a stream a crypt filter of one of the tested shapes.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="name">The shape.</param>
    /// <param name="data">The plain bytes.</param>
    /// <returns>The bytes to store.</returns>
    private static byte[] SetCryptFilter(PdfDictionary dictionary, string name, byte[] data)
    {
        var names = dictionary.Owner!.Names;
        var parameters = new PdfDictionary(dictionary.Owner, 1);
        var filter = name == CryptNames[1] ? "MyCF" : "StdCF";
        filter = name == CryptNames[2] ? "Identity" : filter;
        parameters.Set(KnownName.Name, PdfValue.FromName(names.Intern(System.Text.Encoding.ASCII.GetBytes(filter))));
        if (name != CryptNames[^1])
        {
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.Crypt));
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
            return data;
        }

        dictionary.Set(KnownName.Filter, PdfValue.FromArray(new(null, [PdfValue.FromName(KnownName.Crypt), PdfValue.FromName(KnownName.ASCIIHexDecode)])));
        dictionary.Set(KnownName.DecodeParms, PdfValue.FromArray(new(null, [PdfValue.FromDictionary(parameters), default])));
        return System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(data));
    }

    /// <summary>Compresses bytes with Brotli.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The compressed bytes.</returns>
    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, true))
        {
            brotli.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Gets whether every added stream decodes to the data.</summary>
    /// <param name="store">The reopened file.</param>
    /// <param name="data">The plain bytes.</param>
    /// <returns>Whether all match.</returns>
    private static bool Holds(PdfObjectStore store, byte[] data) =>
        Array.TrueForAll(Names, name => store.Catalog.GetStream(store.Names.Intern(System.Text.Encoding.ASCII.GetBytes(name)))!.DecodeToArray().AsSpan().SequenceEqual(data));
}
