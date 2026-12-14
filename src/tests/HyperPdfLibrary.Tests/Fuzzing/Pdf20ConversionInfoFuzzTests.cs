// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that moving document information preserves existing metadata and never partially applies a refused move.</summary>
public sealed class Pdf20ConversionInfoFuzzTests
{
    /// <summary>How many generated combinations to parse as documents.</summary>
    private const int Samples = 20;

    /// <summary>The namespace of the two custom properties used in each packet.</summary>
    private const string CustomNamespace = "xmlns:pdfx=\"http://ns.adobe.com/pdfx/1.3/\"";

    /// <summary>Compound values cannot be moved to XMP, and an unreadable XMP packet cannot be replaced.</summary>
    [Test]
    public void RefusalKeepsBothOriginals() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (custom, compound, id) =>
            {
                var pdf = ConformancePdf.Page();
                var entryName = custom ? "Department" : "Title";
                var value = compound ? "[]" : $"(Value{id:X2})";
                pdf.TrailerEntries = $"/Info << /{entryName} {value} >>";
                ConformancePdf.AttachXmp(pdf, CustomNamespace, "<incomplete>");
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                var original = session.Store.Trailer.GetRaw(KnownName.Info);
                var packet = session.Store.Catalog.GetStream(KnownName.Metadata);
                Pdf20ConversionInfo.Apply(session);
                return session.HasProblems && session.GetProblems().Single().Clause == (compound ? "14.3.3" : "14.3.2")
                    && session.Store.Trailer.GetRaw(KnownName.Info) == original && session.Store.Catalog.GetStream(KnownName.Metadata) == packet;
            },
            iter: Samples);

    /// <summary>Already matched custom values need no changes to the packet, and only a readable date survives in Info.</summary>
    [Test]
    public void MatchedEntriesAreRemovedWithoutRewritingXmp() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (two, validDate, id) =>
            {
                var pdf = ConformancePdf.Page();
                var value = $"V{id:X2}";
                var date = validDate ? "D:20200102030405Z" : "unknown";
                var other = two ? $" /Other ({value})" : string.Empty;
                pdf.TrailerEntries = $"/Info << /CreationDate ({date}) /Group ({value}){other} >>";
                ConformancePdf.AttachXmp(
                    pdf,
                    $"{CustomNamespace} xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\"",
                    $"<pdfx:Group>{value}</pdfx:Group><pdfx:Other>{value}</pdfx:Other><xmp:CreateDate>2020-01-02T03:04:05Z</xmp:CreateDate>");
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                var packet = session.Store.Catalog.GetStream(KnownName.Metadata);
                Pdf20ConversionInfo.Apply(session);
                var reference = session.Store.Trailer.GetRaw(KnownName.Info);
                var remaining = StoreReading.Resolve(session.Store, reference).AsDictionary();
                var countText = two ? "2 custom document information entries" : "1 custom document information entry";
                return !session.HasProblems && reference.IsReference == validDate && (remaining?.ContainsKey(KnownName.CreationDate) == true) == validDate
                    && Array.Exists(session.GetChanges(), note => note.Description.Contains(countText, StringComparison.Ordinal))
                    && Pdf20ConversionXmp.Write(document, []) == XmpWriteResult.Unchanged && session.Store.Catalog.GetStream(KnownName.Metadata) == packet;
            },
            iter: Samples);

    /// <summary>Absent values are skipped, and characters XML cannot represent are reported rather than written.</summary>
    [Test]
    public void RouteDistinguishesMissingAndUnwritableText() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, absent) =>
        {
            var plan = new Pdf20InfoPlan(new(null));
            var label = $"label{value:X2}";
            return Pdf20ConversionInfo.Route(plan, XmpProperty.Title, label, absent ? null : "  ", null) == Pdf20InfoRoute.Skipped
                && Pdf20ConversionInfo.Route(plan, XmpProperty.Title, label, label + '\0', null) == Pdf20InfoRoute.Left
                && plan.Changes.Count == 0 && plan.Left.Single().Contains(label, StringComparison.Ordinal);
        });
}
