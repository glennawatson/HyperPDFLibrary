// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the stream and parser selected for each embedded font kind.</summary>
public sealed class PdfAFontProgramsFuzzTests
{
    /// <summary>An unavailable program stream.</summary>
    private const string Closed = "closed";

    /// <summary>An available program stream.</summary>
    private const string Readable = "readable";

    /// <summary>The native compact-font subtype for a simple font.</summary>
    private const string Type1C = "Type1C";

    /// <summary>The native compact-font subtype for a CIDFont.</summary>
    private const string CidCompact = "CIDFontType0C";

    /// <summary>The subtype used for a complete OpenType wrapper.</summary>
    private const string OpenType = "OpenType";

    /// <summary>An unavailable compact stream and a readable TrueType program with an unusable encoding produce different outcomes.</summary>
    [Test]
    public void UnreadableCompactDataIsMissingButAnInvalidEncodingIsBroken() =>
        Gen.Byte.Sample(static payload =>
        {
            using var doc = StructureDocuments.Open("/FontDescriptor << >> /Encoding 1");
            var descriptor = doc.Catalog.GetDictionary(KnownName.FontDescriptor)!;
            var compact = PdfAFontStreamsFuzzTests.ClosedStream(payload);
            compact.Dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Type1C));
            descriptor.Set(KnownName.FontFile3, PdfValue.FromStream(compact));
            descriptor.Set(KnownName.FontFile2, PdfValue.FromStream(new(new(doc.Objects), TestFont.Create())));
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            var missing = PdfAFontPrograms.Get(context, new(doc.Catalog, PdfAFontKind.Type1, null));
            var broken = PdfAFontPrograms.Get(context, new(doc.Catalog, PdfAFontKind.TrueType, null));
            return !missing.Present && broken.Present && !broken.Parsed;
        });

    /// <summary>Type 3 and unrecognised kinds do not use a font program. A closed Type 1 stream cannot supply one either.</summary>
    [Test]
    public void UnknownKindsAndUnreadableTypeOneProgramsAreMissing() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(PdfAFontKind.Type1, PdfAFontKind.Type3, (PdfAFontKind)(-1))),
            Gen.Byte)).Sample(static (kind, payload) =>
        {
            using var doc = StructureDocuments.Open("/FontDescriptor << >>");
            doc.Catalog.GetDictionary(KnownName.FontDescriptor)!.Set(KnownName.FontFile, PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(payload)));
            using var budget = FuzzInputs.Budget();
            var result = PdfAFontPrograms.Get(new(doc, PdfALevel.PdfA2B, budget.Token), new(doc.Catalog, kind, null));
            return !result.Present && !result.Parsed;
        });

    /// <summary>Neither an offset past the end nor a length crossing the end gives an OpenType wrapper a readable CFF program.</summary>
    [Test]
    public void CompactTablesMustFitInsideTheirWrapper() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (length, extra) =>
        {
            const int tableOffsetField = 8;
            const int tableLengthField = 12;
            var bytes = TestCffFont.Create();
            var tag = bytes.AsSpan().IndexOf("CFF "u8);
            var field = tag + (length ? tableLengthField : tableOffsetField);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(field), (uint)(bytes.Length + 1 + extra));
            var page = ConformancePdf.Page();
            var stream = page.AddStream("/Subtype /OpenType", bytes);
            page.CatalogEntries = $"/FontDescriptor << /FontFile3 {stream} 0 R >>";
            using var doc = PdfDocumentReader.Open(page.ToBytes(), null);
            using var budget = FuzzInputs.Budget();
            var result = PdfAFontPrograms.Get(new(doc, PdfALevel.PdfA2B, budget.Token), new(doc.Catalog, PdfAFontKind.Type1, null));
            return result.Present && !result.Parsed;
        });

    /// <summary>A composite font without descendants cannot provide a program. A TrueType wrapper without CFF cannot supply a Type 1 program either.</summary>
    [Test]
    public void MissingDescendantOrCompactTableCannotSupplyGlyphs() =>
        Gen.Bool.Sample(static composite =>
        {
            var page = ConformancePdf.Page();
            var stream = page.AddStream("/Subtype /OpenType", TestFont.Create());
            page.CatalogEntries = $"/FontDescriptor << /FontFile3 {stream} 0 R >>";
            using var doc = PdfDocumentReader.Open(page.ToBytes(), null);
            using var budget = FuzzInputs.Budget();
            var program = PdfAFontPrograms.Get(new(doc, PdfALevel.PdfA2B, budget.Token), new(doc.Catalog, composite ? PdfAFontKind.Type0 : PdfAFontKind.Type1, null));
            return !program.IsEmbedded && program.Present != composite;
        });

    /// <summary>Missing and unreadable font data do not count as embeddings. An unsupported encoding on a readable TrueType program is a broken embedding.</summary>
    [Test]
    public void ProgramPresenceRequiresAReadableSource() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<PdfAFontKind>())),
            Gen.Const(shape.Pick("noDescriptor", "empty", Closed, Readable)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte))
            .Sample(
                static (kind, source, compact, validEncoding, value) =>
                {
                    using var doc = StructureDocuments.Open(validEncoding ? "/Encoding /WinAnsiEncoding" : "/Encoding 1");
                    var font = doc.Catalog;
                    if (kind == PdfAFontKind.Type0)
                    {
                        font = new(doc.Objects);
                        font.Set(KnownName.Subtype, PdfValue.FromName(KnownName.CIDFontType2));
                        doc.Catalog.Set(KnownName.DescendantFonts, PdfValue.FromArray(new(doc.Objects, [PdfValue.FromDictionary(font)])));
                    }

                    var descriptor = new PdfDictionary(doc.Objects);
                    if (source != "noDescriptor")
                    {
                        font.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
                    }

                    var nativeKey = kind == PdfAFontKind.Type1 ? KnownName.FontFile : KnownName.FontFile2;
                    var key = compact ? KnownName.FontFile3 : nativeKey;
                    if (source is Closed or Readable)
                    {
                        var stream = source == Closed ? PdfAFontStreamsFuzzTests.ClosedStream(value) : new PdfStream(new(doc.Objects), TestFont.Create());
                        stream.Dictionary.Set(KnownName.Subtype, PdfValue.FromName(compact && kind == PdfAFontKind.Type1 ? KnownName.Type1C : KnownName.OpenType));
                        descriptor.Set(key, PdfValue.FromStream(stream));
                    }

                    using var budget = FuzzInputs.Budget();
                    var result = PdfAFontPrograms.Get(new(doc, PdfALevel.PdfA2B, budget.Token), new(doc.Catalog, kind, null));
                    return result.Present == (source == Readable && kind is PdfAFontKind.Type1 or PdfAFontKind.Type0 or PdfAFontKind.TrueType)
                        && result.IsEmbedded == (source == Readable && (kind == PdfAFontKind.Type0 || (kind == PdfAFontKind.TrueType && validEncoding)));
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Type 1 and CIDFontType0 accept different native subtypes, but both accept a CFF table in an OpenType wrapper.</summary>
    [Test]
    public void CompactFontSelectionDependsOnSubtypeAndContainer() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(Type1C, CidCompact, OpenType, "Unknown")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (cid, subtype, damaged, filtered) =>
            {
                var page = ConformancePdf.Page();
                var data = subtype == OpenType ? TestCffFont.Create() : TestFontPrograms.Cff();
                var stream = page.AddStream($"/Subtype /{subtype} {(filtered ? "/Filter /FlateDecode" : string.Empty)}", damaged ? [] : data);
                var font = $"<< /Subtype /CIDFontType0 /FontDescriptor << /FontFile3 {stream} 0 R >> >>";
                page.CatalogEntries = cid ? $"/F << /DescendantFonts [{font}] >>" : $"/F {font}";
                using var doc = PdfDocumentReader.Open(page.ToBytes(), null);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                var use = new PdfAFontUse(doc.Catalog.GetDictionary(KnownName.F)!, cid ? PdfAFontKind.Type0 : PdfAFontKind.Type1, null);
                var result = PdfAFontPrograms.Get(context, use);
                var accepted = subtype == OpenType || subtype == (cid ? CidCompact : Type1C);
                return ReferenceEquals(result, PdfAFontPrograms.Get(context, use)) && (result.Cff is not null) == (accepted && !filtered && !damaged)
                    && result.IsEmbedded == (result.Cff is not null);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Type 1 and TrueType files use their own decoders, and a CIDFontType2 can also embed TrueType as OpenType.</summary>
    [Test]
    public void NativeProgramsDoNotUseTheCffParser() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(PdfAFontKind.Type1, PdfAFontKind.TrueType, PdfAFontKind.Type0)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(
                static (kind, primary, damaged, filtered) =>
                {
                    var page = ConformancePdf.Page();
                    var type1 = kind == PdfAFontKind.Type1;
                    var cid = kind == PdfAFontKind.Type0;
                    var bytes = type1 ? TestFontPrograms.Type1(out _) : TestFont.Create();
                    var stream = page.AddStream($"/Subtype /OpenType {(filtered ? "/Filter /FlateDecode" : string.Empty)}", damaged ? [] : bytes);
                    var fontFileEntry = "FontFile3";
                    if (primary)
                    {
                        fontFileEntry = type1 ? "FontFile" : "FontFile2";
                    }

                    var font = $"<< /Subtype /CIDFontType2 /FontDescriptor << /{fontFileEntry} {stream} 0 R >> >>";
                    page.CatalogEntries = cid ? $"/F << /DescendantFonts [{font}] >>" : $"/F {font}";
                    using var doc = PdfDocumentReader.Open(page.ToBytes(), null);
                    using var budget = FuzzInputs.Budget();
                    var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                    var result = PdfAFontPrograms.Get(context, new(doc.Catalog.GetDictionary(KnownName.F)!, kind, null));
                    return (result.Type1 is not null) == (type1 && primary && !filtered && !damaged)
                        && (result.TrueType is not null) == (!type1 && !filtered && !damaged) && result.Cff is null;
                },
                iter: FuzzInputs.CombinedCases);
}
