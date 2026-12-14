// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Metadata;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the XMP packet and the trailer information dictionary written during conversion.</summary>
public sealed class PdfAConversionMetadataFuzzTests
{
    /// <summary>A missing creation or modification date is not replaced with an invented date.</summary>
    [Test]
    public void ConversionDoesNotInventInfoDates() =>
        Gen.Bool.Sample(static creation =>
        {
            var page = ConformancePdf.Page();
            page.TrailerEntries = creation ? "/Info << /CreationDate (D:20240101) >>" : "/Info << /ModDate (D:20240101) >>";
            var bytes = page.ToBytes();
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, bytes, budget.Token);
            PdfAConversionMetadata.Write(session);
            var info = doc.Objects.Trailer.GetDictionary(KnownName.Info)!;
            return info.ContainsKey(KnownName.CreationDate) == creation && info.ContainsKey(KnownName.ModDate) != creation;
        });

    /// <summary>If packet generation fails, neither the catalog's metadata nor the information dictionary is replaced.</summary>
    [Test]
    public void FailedPacketLeavesBothMetadataEntriesAlone() =>
        Gen.Enum<PdfALevel>().Sample(static level =>
        {
            var page = ConformancePdf.Page();
            page.TrailerEntries = "/Info << /Title (sample) >>";
            var bytes = page.ToBytes();
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, level, bytes, budget.Token);
            var detached = new PdfDictionary(null);
            detached.Set(KnownName.Trapped, PdfValue.FromName(KnownName.Name));
            PdfAConversionMetadata.Install(session, null, detached, default, null);
            return session.HasProblems && session.GetChanges().Length == 0 && !doc.Catalog.ContainsKey(KnownName.Metadata)
                && doc.Objects.Trailer.GetDictionary(KnownName.Info)?.GetText(KnownName.Title) == "sample" && PdfAConversionMetadata.TrappedText(detached) is null;
        });

    /// <summary>A retained property needs both a matching expanded namespace and its exact case-sensitive name.</summary>
    [Test]
    public void ExpandedNamesSelectThePropertiesToKeep() =>
        Gen.Select(Gen.Bool, Gen.OneOf("valid", "prefix", "missing", "case")).Sample(static (extra, spelling) =>
            CheckSchema(XmpMetadata.DublinCoreNamespace, "format title creator description subject", extra, spelling)
                && CheckSchema(XmpMetadata.PdfNamespace, "Keywords Producer Trapped", extra, spelling)
                && CheckSchema(XmpMetadata.XmpNamespace, "CreatorTool CreateDate ModifyDate MetadataDate", extra, spelling)
                && CheckSchema(XmpMetadata.PdfAIdNamespace, "part conformance rev amd corr", extra, spelling)
                && CheckSchema(XmpMetadata.PdfUaIdNamespace, "part", extra, spelling)
                && !PdfAConversionMetadata.IsKeptProperty("{other}title") && !PdfAConversionMetadata.IsKeptProperty(string.Empty));

    /// <summary>PDF/A-4 writes only a required modification date to Info; older parts retain cleaned, matching document properties.</summary>
    [Test]
    public void CleanInfoAndXmpAgree() =>
        Gen.Select(
            Gen.Enum<PdfALevel>(),
            Gen.OneOf("true", "false", "/Unknown", "/False", "/True", "/None"),
            Gen.OneOf("<EFBBBF48>", "(H)", "()", "<01>", "/invalid"),
            Gen.Bool,
            Gen.Bool).Sample(
                static (level, trapped, title, piece, direct) =>
                {
                    var page = ConformancePdf.Page();
                    page.CatalogEntries = piece ? "/PieceInfo << >>" : string.Empty;
                    const string oldProperties = "<dc:title>Old title</dc:title><extra:unretained>x</extra:unretained>";
                    ConformancePdf.AttachXmp(page, $"xmlns:dc=\"{XmpMetadata.DublinCoreNamespace}\" xmlns:extra=\"urn:other\"", oldProperties);
                    var info = $"<< /Title {title} /Trapped {trapped} /Author (author) /Producer (producer) /CreationDate (bad) /ModDate (D:20240101) >>";
                    var objectNumber = page.AddObject(info);
                    page.TrailerEntries = direct ? $"/Info {info}" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/Info {objectNumber} 0 R");
                    var bytes = page.ToBytes();
                    using var doc = PdfDocumentReader.Open(bytes, null);
                    using var budget = FuzzInputs.Budget();
                    var session = new PdfAConversionSession(doc, level, bytes, budget.Token);
                    PdfAConversionMetadata.Write(session);
                    var xmp = PdfDocumentMetadata.ReadOwnerXmp(doc, session.Store.Catalog, budget.Token)!;
                    var cleaned = session.Store.Trailer.GetDictionary(KnownName.Info);
                    var expected = trapped switch { "true" or "/True" => "True", "false" or "/False" => "False", "/Unknown" => "Unknown", _ => null };
                    var hasTitle = title is "(H)" or "<EFBBBF48>";
                    if (xmp.Title != (hasTitle ? "H" : "Old title") || xmp.Trapped != expected || xmp.ModifyDate is null || xmp.CreateDate is not null || xmp.Creators is not ["author"])
                    {
                        return false;
                    }

                    if (session.Part == PdfAClaim.Part4)
                    {
                        return piece ? cleaned is { Count: 1 } && cleaned.ContainsKey(KnownName.ModDate) : cleaned is null;
                    }

                    return cleaned is not null && cleaned.ContainsKey(KnownName.Title) == hasTitle && !cleaned.ContainsKey(KnownName.CreationDate)
                        && (expected is null ? !cleaned.ContainsKey(KnownName.Trapped) : session.Store.Names.GetString(cleaned.GetName(KnownName.Trapped)) == expected);
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Checks the members of one predefined schema.</summary>
    /// <param name="space">The namespace.</param>
    /// <param name="members">The schema's retained property names.</param>
    /// <param name="extra">Whether to add an unknown suffix.</param>
    /// <param name="spelling">How the name is written.</param>
    /// <returns>Whether all names match the expected retention policy.</returns>
    private static bool CheckSchema(string space, string members, bool extra, string spelling)
    {
        foreach (var name in members.Split(' '))
        {
            var key = spelling switch
            {
                "prefix" => $"prefix:{name}",
                "missing" => $"{{{space}{name}",
                "case" => $"{{{space}}}{name.ToUpperInvariant()}",
                _ => $"{{{space}}}{name}",
            };
            if (PdfAConversionMetadata.IsKeptProperty(extra ? $"{key}Other" : key) != (!extra && spelling == "valid"))
            {
                return false;
            }
        }

        return true;
    }
}
