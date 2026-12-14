// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Creation;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the list owner, numbering scheme and effective PDF version of a new or edited list.</summary>
public sealed class PdfTagListNumberingFuzzTests
{
    /// <summary>PDF 2.0 numbering is available after a catalog upgrade, including on documents that have not been saved yet.</summary>
    [Test]
    public void HeaderAndCatalogSelectPermittedSchemes() =>
        Gen.Select(Gen.Enum<PdfHeaderVersion>(), Gen.Bool, Gen.Bool, Gen.Enum<PdfListNumbering>()).Sample(static (header, upgrade, list, numbering) =>
        {
            var builder = new PdfDocumentBuilder { Version = header };
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            store.Version = header switch { PdfHeaderVersion.Pdf20 => "2.0", PdfHeaderVersion.Pdf17 => "1.7", _ => "1.4" };
            if (upgrade)
            {
                builder.CatalogEntries.Set(KnownName.Version, PdfValue.FromName(builder.Names.Intern("2.0"u8)));
                store.Catalog.Set(KnownName.Version, PdfValue.FromName(store.Names.Intern("2.0"u8)));
            }

            var modern = upgrade || header == PdfHeaderVersion.Pdf20;
            return Check(builder, numbering, list, modern) && Check(new PdfObjectStoreSink(store), numbering, list, modern)
                && Check(new ListSink(), numbering, list, false);
        });

    /// <summary>Undefined schemes are rejected both when requested and when asked for a spelling.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task InvalidNumberingHasNoAttributeSpelling() =>
        Gen.Byte.SampleAsync(static async value =>
        {
            var invalid = (PdfListNumbering)(-1 - value);
            var sink = new ListSink();
            await Assert.That(() => PdfTagListNumbering.Validate(sink, PdfStructureType.List, new(PdfTagOptions.Default, invalid))).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => PdfTagListNumbering.Create(sink, invalid)).Throws<ArgumentOutOfRangeException>();
        });

    /// <summary>Validates one scheme and reads its owner and value from the emitted dictionary.</summary>
    /// <param name="sink">The output sink.</param>
    /// <param name="numbering">The numbering scheme.</param>
    /// <param name="list">Whether the structure type is a list.</param>
    /// <param name="modern">Whether PDF 2.0 features are available.</param>
    /// <returns>Whether the scheme follows the requested version and structure constraints.</returns>
    private static bool Check(IPdfObjectSink sink, PdfListNumbering numbering, bool list, bool modern)
    {
        var type = list ? PdfStructureType.List : PdfStructureType.Paragraph;
        PdfTagListNumbering.Validate(sink, type, PdfTagOptions.Default);
        var allowed = list && (modern || numbering is not (PdfListNumbering.Unordered or PdfListNumbering.Ordered or PdfListNumbering.Description));
        try
        {
            PdfTagListNumbering.Validate(sink, type, new(PdfTagOptions.Default, numbering));
        }
        catch (ArgumentException)
        {
            return !allowed;
        }

        var dictionary = PdfTagListNumbering.Create(sink, numbering);
        return allowed && sink.Names.GetString(dictionary.GetName(KnownName.O)) == "List"
            && sink.Names.GetString(dictionary.GetName(sink.Names.Intern("ListNumbering"u8))) == numbering.ToString();
    }
}
