// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Metadata;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the PDF/A information dictionary and its XMP equivalents describe the same values.</summary>
public sealed class PdfAMetadataCrosswalkFuzzTests
{
    /// <summary>A missing XMP date is distinct even from the earliest valid Info date.</summary>
    [Test]
    public void MissingDatesAreRestored() =>
        Gen.Bool.Sample(static earliest =>
        {
            using var budget = FuzzInputs.Budget();
            var info = new PdfDictionary(null);
            var date = earliest ? DateTimeOffset.MinValue : DateTimeOffset.UnixEpoch;
            info.Set(KnownName.ModDate, PdfValue.FromString(earliest ? "D:00010101000000Z"u8.ToArray() : "D:19700101000000Z"u8.ToArray()));
            List<XmpChange> changes = [];
            PdfAMetadataCrosswalk.AddInfoSync(changes, info, XmpParser.Parse([], budget.Token), new());
            return changes is [var modified] && modified.Property == XmpProperty.Modified && modified.Value == PdfDocumentMetadataEditing.FormatXmpDate(date);
        });

    /// <summary>Checks the missing, equal and different cases for XMP lists and scalar properties.</summary>
    [Test]
    public void InfoChangesRepairOnlyUneditedProperties() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (many, same, overrideDate, suffix) =>
        {
            using var budget = FuzzInputs.Budget();
            var title = string.Create(CultureInfo.InvariantCulture, $"Article {suffix}");
            var xml = $"""
                <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                  <rdf:Description xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmp:CreateDate="1970-01-01T00:00:00Z">
                    <dc:title>{title}</dc:title>
                    <dc:creator><rdf:Seq><rdf:li>writer</rdf:li>{(many ? "<rdf:li>artist</rdf:li>" : string.Empty)}</rdf:Seq></dc:creator>
                  </rdf:Description>
                </rdf:RDF>
                """;
            var packet = Encoding.UTF8.GetBytes(xml);
            var current = XmpParser.Parse(packet, budget.Token);
            var info = new PdfDictionary(null);
            var author = same ? " writer " : "new author";
            info.Set(KnownName.Title, PdfValue.FromString(PdfText.Encode(title)));
            info.Set(KnownName.Author, PdfValue.FromString(PdfText.Encode(author)));
            info.Set(KnownName.CreationDate, PdfValue.FromString(same ? "D:19700101000000Z"u8.ToArray() : "D:20251212000000Z"u8.ToArray()));
            var edit = new PdfMetadataEdit { Modified = DateTimeOffset.UnixEpoch, Created = overrideDate ? DateTimeOffset.UnixEpoch : null };
            List<XmpChange> changes = [];
            PdfAMetadataCrosswalk.AddInfoSync(changes, null, current, edit);
            PdfAMetadataCrosswalk.AddInfoSync(changes, info, current, edit);
            var needsAuthor = many || !same;
            var needsDate = !same && !overrideDate;
            if (changes.Exists(static c => c.Property == XmpProperty.Author) != needsAuthor || changes.Exists(static c => c.Property == XmpProperty.Created) != needsDate
                || changes.Count != (needsAuthor ? 1 : 0) + (needsDate ? 1 : 0))
            {
                return false;
            }

            if (PdfAMetadataCrosswalk.Holds(current, [new(XmpProperty.Author, author)]) == needsAuthor
                || !PdfAMetadataCrosswalk.Holds(current, [new(XmpProperty.Subject, string.Empty)]) || PdfAMetadataCrosswalk.Holds(current, [new(XmpProperty.Title, string.Empty)]))
            {
                return false;
            }

            return XmpEditor.TryApply(packet, changes.ToArray(), out var rewritten)
                && PdfAMetadataCrosswalk.Holds(XmpParser.Parse(rewritten ?? packet, budget.Token), changes);
        });
}
