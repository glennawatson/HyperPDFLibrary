// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks revision boundaries both with a cross-reference table and when only end markers remain.</summary>
public sealed class StoreRevisionsFuzzTests
{
    /// <summary>PDF's first free number follows the catalog and page-tree objects.</summary>
    private const int Size = 3;

    /// <summary>A partial table or object header supplies no revision trailer, and an outlying previous offset is a format error.</summary>
    [Test]
    public void PartialSectionsDoNotProduceRevisions() =>
        Gen.Select(Gen.Byte, Gen.OneOf("xref ", "1 0 ", "unknown ", "1 0 obj 0 endobj ")).Sample(static (padding, section) =>
        {
            var bytes = Encoding.ASCII.GetBytes($"{new string(' ', padding)}{section}");
            using var store = new PdfObjectStore(new MemoryPdfByteSource(bytes), true, new());
            if (StoreRevisions.ReadSectionTrailer(store, padding) is not null)
            {
                return false;
            }

            store.XrefState.StartXref = bytes.Length + padding;
            try
            {
                _ = StoreRevisions.ReadSectionOffsets(store, new long[PdfLimits.MaxXrefSections]);
                return false;
            }
            catch (PdfException ex)
            {
                return ex.Error == PdfError.Format;
            }
        });

    /// <summary>Each marker closes exactly one revision, including at most one following line ending.</summary>
    [Test]
    public void MarkerBoundsFollowLineEndings() =>
        Gen.Select(Gen.OneOf(string.Empty, "\r", "\n", "\r\n"), Gen.Byte, Gen.Bool).Sample(static (ending, suffix, markers) =>
        {
            var prefix = $"part{suffix:X2}";
            var text = markers ? $"{prefix}%%EOF{ending}{prefix}%%EOF{ending}" : prefix;
            using var store = new PdfObjectStore(new MemoryPdfByteSource(Encoding.ASCII.GetBytes(text)), true, new());
            var revisions = StoreRevisions.ReadRevisions(store);
            if (!markers)
            {
                return revisions.AsSpan().SequenceEqual([new PdfRevision(0, -1, text.Length, text.Length)]);
            }

            var marker = prefix.Length + StoreRevisions.EndMarkerLength;
            var end = marker + ending.Length;
            PdfRevision[] expected = [new(0, -1, marker, end), new(1, -1, end + marker, text.Length)];
            var sections = new PdfRevision[expected.Length + 1];
            var added = StoreRevisions.AddRevision(store, sections, 0, 0);
            var duplicate = StoreRevisions.AddRevision(store, sections, added, 1);
            var second = StoreRevisions.AddRevision(store, sections, duplicate, end);
            return revisions.SequenceEqual(expected) && added == 1 && duplicate == added && second == expected.Length
                && StoreRevisions.AddRevision(store, sections, second, text.Length) == (ending.Length == 0 ? second : second + 1);
        });

    /// <summary>Opening a raw revision does not take ownership of the source or change what the parent sees.</summary>
    [Test]
    public void TableRevisionsHaveIndependentStores() =>
        Gen.Byte.Sample(static value =>
        {
            var builder = new RawPdf().Object(1, $"<< /Type /Catalog /Pages 2 0 R /Example {value} >>").Object(Size - 1, "<< /Type /Pages /Count 0 /Kids [] >>");
            var bytes = builder.Table(Size, "/Root 1 0 R").ToArray();
            using var store = StoreOpening.Open(bytes, null);
            var revision = StoreRevisions.ReadRevisions(store).Single();
            using var parsed = StoreRevisions.OpenRevision(store, revision.EndOffset);
            var id = store.Trailer.GetRaw(KnownName.Root).AsReference();
            long? rawValue;
            using (var raw = StoreRevisions.OpenRawRevision(store, revision.EndOffset))
            {
                rawValue = StoreReading.GetDictionary(raw, id)?.GetInteger(raw.Names.Intern("Example"));
            }

            return parsed.Catalog.GetInteger(parsed.Names.Intern("Example")) == value && !store.Source.IsDisposed && rawValue == value
                && revision.XrefOffset == store.StartXref && StoreRevisions.GetDefinitionOffset(store, id.Number) == builder.OffsetOf(1);
        });
}
