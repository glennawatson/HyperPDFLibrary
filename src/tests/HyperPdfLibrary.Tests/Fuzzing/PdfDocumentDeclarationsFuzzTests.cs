// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Metadata;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how claims and extension schemas survive changes to a document's XMP packet.</summary>
public sealed class PdfDocumentDeclarationsFuzzTests
{
    /// <summary>The dictionary entries of an XMP stream.</summary>
    private const string MetadataEntries = "/Type /Metadata /Subtype /XML";

    /// <summary>A character XML cannot hold that no field check rejects.</summary>
    private const char Unwritable = (char)0xFFFF;

    /// <summary>The start of a packet with an open RDF element.</summary>
    private const string Open = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>";

    /// <summary>The end of the packet.</summary>
    private const string Close = "</rdf:RDF></x:xmpmeta>";

    /// <summary>A packet that cannot take, keep or lose a declaration safely is left alone and the edit is refused.</summary>
    [Test]
    public void UnsafePacketsAreNotEdited() =>
        Gen.Byte.Sample(static suffix =>
        {
            var profile = string.Create(CultureInfo.InvariantCulture, $"https://example.org/profiles/{suffix}");
            var other = $"{profile}/next";

            using var bare = WithPacket("<x:xmpmeta xmlns:x='adobe:ns:meta/'/>");
            using var loose = WithPacket($"{Open}<rdf:Description xmlns:pdfd='http://pdfa.org/declarations/'><pdfd:conformsTo>{profile}</pdfd:conformsTo></rdf:Description>{Close}");
            using var empty = StructureDocuments.Open(string.Empty);
            if (!Refused(() => PdfDocumentDeclarations.Add(bare, new(profile, []))) || !Refused(() => PdfDocumentDeclarations.Remove(loose, profile))
                || !Refused(() => PdfDocumentDeclarations.Add(empty, new(profile, [new(new(Unwritable, 1), null, null, null)]))))
            {
                return false;
            }

            using var seed = WithPacket($"{Open}{Close}");
            PdfDocumentDeclarations.Add(seed, new(profile, []));
            var declared = Packet(seed);
            const string Archival = "<rdf:Description rdf:about='' xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='2' pdfaid:conformance='B'/>";

            // XML allows space before the closing bracket of an end tag, which hides the place the extension schema goes.
            using var spaced = WithPacket(declared.Replace("</rdf:RDF>", $"{Archival}</rdf:RDF >", StringComparison.Ordinal));
            return Refused(() => PdfDocumentDeclarations.Add(spaced, new(other, []))) && Utf16IsRefused(declared, profile, other);
        });

    /// <summary>Declaration edits preserve claim association, escaped text and older metadata.</summary>
    [Test]
    public void ProfilesRemainIndependentAfterRemovalAndUndo() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (suffix, existing, archival) =>
        {
            var claim = new PdfDeclarationClaim("Validator & Co", "2019-01-17", $"Pass <{suffix}>", "https://example.org/report");
            var profile = string.Create(CultureInfo.InvariantCulture, $"https://example.org/profiles/{suffix}");
            var second = $"{profile}/next";
            var packet = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>"
                + (archival ? "<rdf:Description rdf:about='' xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='2' pdfaid:conformance='B'/>" : string.Empty)
                + "</rdf:RDF></x:xmpmeta>";
            using var doc = StructureDocuments.Open(existing ? "/Metadata 4 0 R" : string.Empty, MiniPdf.Stream(MetadataEntries, packet));
            if (PdfDocumentDeclarations.Remove(doc, profile))
            {
                return false;
            }

            PdfDocumentDeclarations.Add(doc, new(profile, [claim]));
            PdfDocumentDeclarations.Add(doc, new(second, []));
            PdfDocumentDeclarations.Add(doc, new(profile, []));
            var before = PdfDocumentMetadata.GetXmp(doc)!.Declarations;
            if (before.Length != 1 + 1 || before.Single(d => d.ConformsTo == profile).ClaimData.Single() != claim || !PdfDocumentDeclarations.Remove(doc, second))
            {
                return false;
            }

            return PdfDocumentMetadata.GetXmp(doc)!.Declarations.Single().ConformsTo == profile && !PdfDocumentDeclarations.Remove(doc, second)
                && PdfDocumentEditing.Undo(doc) && PdfDocumentMetadata.GetXmp(doc)!.Declarations.Any(d => d.ConformsTo == second);
        });

    /// <summary>Opens a document whose XMP metadata is a packet.</summary>
    /// <param name="packet">The packet, in characters of one byte.</param>
    /// <returns>The document.</returns>
    private static PdfDocument WithPacket(string packet) =>
        StructureDocuments.Open("/Metadata 4 0 R", MiniPdf.Stream(MetadataEntries, packet));

    /// <summary>Reads the XMP packet of a document.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The packet as text.</returns>
    private static string Packet(PdfDocument document) =>
        Encoding.UTF8.GetString(document.Catalog.GetStream(KnownName.Metadata)!.DecodeToArray());

    /// <summary>Determines whether an edit is refused.</summary>
    /// <param name="edit">The edit.</param>
    /// <returns><see langword="true"/> when it throws the documented exception.</returns>
    private static bool Refused(Action edit)
    {
        try
        {
            edit();
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>Checks that a packet marked as UTF-16 is neither added to nor cut.</summary>
    /// <param name="declared">A packet that declares a profile.</param>
    /// <param name="profile">The profile declared.</param>
    /// <param name="other">A profile not declared.</param>
    /// <returns><see langword="true"/> when both edits are refused.</returns>
    private static bool Utf16IsRefused(string declared, string profile, string other)
    {
        // Two bytes before the packet stand for the byte order mark, so the file's offsets stay right when they are replaced.
        const string Mark = "~~";
        var packet = declared[declared.IndexOf("<x:xmpmeta", StringComparison.Ordinal)..];
        var bytes = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /Metadata 3 0 R >>",
            "<< /Type /Pages /Count 0 /Kids [] >>",
            MiniPdf.Stream(MetadataEntries, Mark + packet));
        var at = bytes.AsSpan().IndexOf("~~"u8);
        bytes[at] = byte.MaxValue;
        bytes[at + 1] = byte.MaxValue - 1;
        using var document = PdfDocumentReader.Open(bytes, null);
        return Refused(() => PdfDocumentDeclarations.Add(document, new(other, []))) && Refused(() => PdfDocumentDeclarations.Remove(document, profile));
    }
}
