// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks output profile selection and which other intents may share the PDF/A output profile.</summary>
public sealed class PdfAConversionOutputIntentFuzzTests
{
    /// <summary>Size of the ICC header.</summary>
    private const int HeaderSize = 128;

    /// <summary>The major version field of the ICC header.</summary>
    private const int MajorVersion = 8;

    /// <summary>ICC signature for the device class.</summary>
    private const int DeviceClass = 12;

    /// <summary>ICC signature for the device colour space.</summary>
    private const int Space = 16;

    /// <summary>The maximum ICC versions for the first and later parts.</summary>
    private const int EarlierVersion = 2;

    /// <summary>The newest ICC version for PDF/A-2 onwards.</summary>
    private const int LaterVersion = 4;

    /// <summary>Names in an unused resource do not force a device profile. A CMYK intent may still be needed for actual CMYK graphics.</summary>
    [Test]
    public void UndrawnDeviceColoursDoNotConflict() =>
        Gen.Bool.Sample(static cmyk =>
        {
            var page = ConformancePdf.Page();
            if (cmyk)
            {
                ConformancePdf.Intent(page, ConformancePdf.PdfASubtype, ConformancePdf.CmykProfile(), ConformancePdf.CmykComponents);
            }

            var bytes = page.ToBytes();
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, bytes, budget.Token);
            var facts = new PdfAConversionFacts { UsesRgb = true, UsesCmyk = true };
            var result = PdfAConversionOutputIntent.Apply(session, facts);
            return !session.HasProblems && facts.UsesCmyk == cmyk && facts.UsesRgb != cmyk && result == (cmyk ? "CMYK" : "RGB ");
        });

    /// <summary>Examines version, device class and colour signature only on a readable indirect stream with a full header.</summary>
    [Test]
    public void ProfileHeadersAreEditionSpecific() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<PdfALevel>())),
            Gen.Int[1, LaterVersion + 1],
            Gen.Const(shape.Pick("prtr", "mntr", "scnr")),
            Gen.Const(shape.Pick("RGB ", "CMYK", "GRAY", "Lab ")),
            Gen.Const(shape.Pick("stream", "short", "direct", "dictionary", "filter", "image", "damaged")))).Sample(
            static (level, version, device, space, kind) =>
            {
                var page = ConformancePdf.Page();
                var header = new byte[HeaderSize];
                header[MajorVersion] = (byte)version;
                _ = Encoding.ASCII.GetBytes(device, header.AsSpan(DeviceClass));
                _ = Encoding.ASCII.GetBytes(space, header.AsSpan(Space));
                var filter = kind switch { "filter" => "/Filter /MissingCodec", "image" => "/Filter /DCTDecode", "damaged" => "/Filter /FlateDecode", _ => string.Empty };
                var number = kind == "dictionary" ? page.AddObject("<< >>") : page.AddStream(filter, kind == "short" ? [] : header);
                var bytes = page.ToBytes();
                using var doc = PdfDocumentReader.Open(bytes, null);
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, level, bytes, budget.Token);
                var reference = kind == "direct" ? PdfValue.Null : PdfValue.FromReference(new(number, 0));
                var valid = kind == "stream" && version <= (session.Part == PdfAClaim.Part1 ? EarlierVersion : LaterVersion) && device != "scnr" && space != "Lab ";
                return PdfAConversionOutputIntent.ReadProfileSpace(session, reference) == (valid ? space : null);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Selection keeps one PDF/A intent, and other intents only when they have no profile or share the selected profile.</summary>
    [Test]
    public void SelectedProfileDescribesTheDrawnColours() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(Enum.GetValues<PdfALevel>())))).Sample(
            static (rgb, cmyk, pdfa, originalCmyk, level) =>
            {
                var page = ConformancePdf.Page();
                page.Content = $"{(rgb ? "1 0 0 rg 0 0 10 10 re f" : string.Empty)} {(cmyk ? "0 1 0 0 k 0 0 10 10 re f" : string.Empty)}";
                var profile = originalCmyk ? ConformancePdf.CmykProfile() : PdfAFixtures.RgbProfile();
                var number = page.AddStream(originalCmyk ? "/N 4" : "/N 3", profile);
                var key = string.Create(CultureInfo.InvariantCulture, $"/DestOutputProfile {number} 0 R");
                var type = pdfa ? ConformancePdf.PdfASubtype : "GTS_PDFX";
                page.CatalogEntries = $"/OutputIntents [false << /S /{type} {key} /DestOutputProfileRef << >> >> << /S /Other {key} >> << /S /Other /DestOutputProfile true >> << /S /None >>]";
                var bytes = page.ToBytes();
                using var doc = PdfDocumentReader.Open(bytes, null);
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, level, bytes, budget.Token);
                var facts = new PdfAConversionFacts { UsesCmyk = cmyk, UsesRgb = rgb };
                var selected = PdfAConversionOutputIntent.Apply(session, facts);
                if (selected is null)
                {
                    return session.HasProblems && facts.UsesCmyk && (facts.UsesRgb || !originalCmyk);
                }

                var intents = doc.Objects.Catalog.GetArray(doc.Objects.Names.Intern("OutputIntents"u8))!;
                var first = intents.GetDictionary(0)!;
                var dest = doc.Objects.Names.Intern("DestOutputProfile"u8);
                var profileRef = first.GetRaw(dest);
                return !session.HasProblems && (!facts.UsesCmyk || selected == "CMYK") && (!facts.UsesRgb || selected == "RGB ")
                    && first.GetName(KnownName.S) == doc.Objects.Names.Intern("GTS_PDFA1"u8) && PdfAConversionOutputIntent.ReadProfileSpace(session, profileRef) == selected
                    && Enumerable.Range(0, intents.Count).Select(intents.GetDictionary).All(intent => intent is not null && !intent.ContainsKey(doc.Objects.Names.Intern("DestOutputProfileRef"u8))
                        && (!intent.ContainsKey(dest) || intent.GetRaw(dest).AsReference() == profileRef.AsReference()));
            },
            iter: FuzzInputs.CombinedCases);
}
