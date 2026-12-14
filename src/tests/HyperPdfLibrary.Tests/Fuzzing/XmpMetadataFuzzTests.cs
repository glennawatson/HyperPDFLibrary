// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks typed XMP views against the source fields, including caller-supplied property dictionaries.</summary>
public sealed class XmpMetadataFuzzTests
{
    /// <summary>The RDF namespace used by XMP packets.</summary>
    internal const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /// <summary>The samples per property.</summary>
    private const int Samples = 64;

    /// <summary>A local name longer than the span lookup's stack buffer.</summary>
    private const int LongName = 512;

    /// <summary>Typed metadata accessors return the corresponding source fields without changing their spelling.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    [Test]
    public void TypedProperties(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            (number, marked) =>
            {
                var value = number.ToString(CultureInfo.InvariantCulture);
                const string Date = "2024-01-02T03:04:05Z";
                var packet = $$"""
                    <r:RDF xmlns:r="{{Rdf}}"><r:Description
                    xmlns:d="{{XmpMetadata.DublinCoreNamespace}}" xmlns:p="{{XmpMetadata.PdfNamespace}}" xmlns:x="{{XmpMetadata.XmpNamespace}}"
                    xmlns:a="{{XmpMetadata.PdfAIdNamespace}}" xmlns:u="{{XmpMetadata.PdfUaIdNamespace}}" xmlns:m="{{XmpMetadata.XmpMediaManagementNamespace}}"
                    xmlns:s="{{XmpMetadata.XmpRightsNamespace}}" xmlns:g="{{XmpMetadata.PdfXNamespace}}"
                    d:title="{{value}}" d:creator="{{value}}" d:description="{{value}}" d:subject="{{value}}" d:rights="{{value}}"
                    p:Producer="{{value}}" p:Keywords="{{value}}" p:PDFVersion="{{value}}" p:Trapped="{{value}}" x:CreatorTool="{{value}}"
                    x:CreateDate="2024" x:ModifyDate="{{Date}}" x:MetadataDate="{{Date}}"
                    a:part="{{value}}" a:conformance="{{value}}" a:rev="{{value}}" u:part="{{value}}"
                    m:DocumentID="{{value}}" m:InstanceID="{{value}}" m:OriginalDocumentID="{{value}}"
                    s:Marked="{{marked}}" s:Owner="{{value}}" s:UsageTerms="{{value}}" s:WebStatement="{{value}}" g:GTS_PDFXVersion="{{value}}"/></r:RDF>
                    """;
                var bytes = Encoding.UTF8.GetBytes(packet);
                var metadata = XmpParser.Parse(bytes, cancellationToken);
                string?[] scalars = [metadata.Title, metadata.Description, metadata.Rights, metadata.Producer, metadata.Keywords, metadata.PdfVersion, metadata.Trapped, metadata.CreatorTool,
                    metadata.PdfAConformance, metadata.DocumentId, metadata.InstanceId, metadata.OriginalDocumentId, metadata.UsageTerms, metadata.WebStatement, metadata.PdfXVersion];
                var date = DateTimeOffset.Parse(Date, CultureInfo.InvariantCulture);
                return metadata.IsWellFormed && metadata.RawPacket.AsSpan().SequenceEqual(bytes) && Array.TrueForAll(scalars, item => item == value)
                    && metadata.Creators.SequenceEqual([value]) && metadata.Subjects.SequenceEqual([value]) && metadata.RightsOwners.SequenceEqual([value])
                    && metadata.PdfAPart == number && metadata.PdfARevision == number && metadata.PdfUaPart == number && metadata.RightsMarked == marked
                    && metadata.CreateDate?.Year == date.Year && metadata.ModifyDate == date && metadata.MetadataDate == date;
            },
            iter: Samples);

    /// <summary>The public snapshot accepts any read-only dictionary and distinguishes absent, empty and populated entries.</summary>
    [Test]
    public void LookupUsesSourceDictionary() =>
        Gen.Select(Gen.String, Gen.String.Array, Gen.Bool).Sample(static (suffix, values, longName) =>
        {
            const string Namespace = "urn:example:property";
            var name = longName ? $"{new string('n', LongName)}{suffix}" : suffix;
            var key = XmpMetadata.Key(Namespace, name);
            var data = new Dictionary<string, string[]>(StringComparer.Ordinal) { [key] = values };
            var noSpan = EqualityComparer<string>.Create(static (a, b) => a == b, static s => s.GetHashCode(StringComparison.Ordinal));
            ReadOnlyDictionary<string, string[]>[] variants = [data.AsReadOnly(), new XmpPropertyDictionary(data), new XmpPropertyDictionary(new(data, noSpan))];
            return Array.TrueForAll(variants, properties =>
            {
                var metadata = new XmpMetadata([], properties, true);
                return metadata.GetValue(Namespace, name) == values.FirstOrDefault() && metadata.GetValues(Namespace, name).SequenceEqual(values)
                    && metadata.GetValue(string.Empty, name) is null && metadata.GetValues(string.Empty, name).Length == 0 && metadata.RightsMarked is null;
            });
        });

    /// <summary>The displayed information uses the preferred source for the document version, with a fallback for absent values.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    [Test]
    public void ResolveInformation(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick([null, string.Empty, "?", "1.7", "2.0"])),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            (version, hasXmp, hasInfo) =>
            {
                const string Stamp = "2025-03-02T00:00:00Z";
                var bytes = Encoding.UTF8.GetBytes($"""
                    <r:RDF xmlns:r="{Rdf}"><r:Description xmlns:d="{XmpMetadata.DublinCoreNamespace}" xmlns:x="{XmpMetadata.XmpNamespace}"
                        d:title="XMP" d:creator="XMP" d:subject="XMP" x:CreateDate="{Stamp}" x:ModifyDate="{Stamp}"/></r:RDF>
                    """);
                var xmp = hasXmp ? XmpParser.Parse(bytes, cancellationToken) : XmpMetadata.Empty;
                var info = new PdfDocumentInfo
                {
                    Version = version,
                    Title = hasInfo ? "Info" : " ",
                    Created = hasInfo ? DateTimeOffset.UnixEpoch : null,
                    Modified = hasInfo ? DateTimeOffset.UnixEpoch : null,
                };
                var result = XmpInfoResolver.Resolve(info, xmp);
                var preferXmp = version == "2.0" || !hasInfo;
                var expectedDate = preferXmp ? xmp.CreateDate ?? info.Created : info.Created;
                var expectedText = hasInfo ? "Info" : null;
                if (preferXmp && hasXmp)
                {
                    expectedText = "XMP";
                }

                return result.Title == expectedText && result.Created == expectedDate && result.Modified == expectedDate && result.Keywords == xmp.Subjects.FirstOrDefault();
            },
            iter: Samples);
}
