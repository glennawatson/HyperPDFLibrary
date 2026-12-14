// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a save never keeps a PDF/UA claim the file cannot meet.</summary>
public sealed class PdfUaClaimGuardFuzzTests
{
    /// <summary>The number of generated combinations.</summary>
    private const int Samples = 200;

    /// <summary>The metadata stream's object number.</summary>
    private const int MetadataNumber = 7;

    /// <summary>The newest PDF/UA part.</summary>
    private const int LastPart = 2;

    /// <summary>A metadata packet naming a PDF/UA part, with the part left to fill in.</summary>
    private const string PacketText =
        "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
        + "<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"{part}\"/></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";

    /// <summary>How the file holds its claim.</summary>
    private enum Packet
    {
        /// <summary>A sound packet.</summary>
        Sound = 0,

        /// <summary>A packet cut short, which cannot be edited.</summary>
        Cut = 1,

        /// <summary>A packet in a stream written in the catalog itself.</summary>
        Direct = 2,
    }

    /// <summary>What the caller asks for when the claim cannot be met.</summary>
    private enum Policy
    {
        /// <summary>No report to say.</summary>
        NoReport = 0,

        /// <summary>Refuse the save.</summary>
        Refuse = 1,

        /// <summary>Remove the claim.</summary>
        Remove = 2,
    }

    /// <summary>A save that must check a claim either refuses or removes it, and says which.</summary>
    [Test]
    public void UnmetClaimsNeverSurvive() =>
        Gen.Select(Gen.Int[1, LastPart], Gen.Enum<Packet>(), Gen.Enum<Policy>(), Gen.Bool, Gen.Bool).Sample(
            static (part, packet, policy, wholeFile, edited) =>
            {
                using var store = StoreOpening.Open(Build(part), null);
                Prepare(store, packet, edited);
                var report = policy == Policy.NoReport ? null : new PdfSaveReport { UnmetUaClaim = policy == Policy.Remove ? PdfUaUnmetClaimAction.RemoveClaim : PdfUaUnmetClaimAction.Refuse };
                var checkedSave = wholeFile || edited || packet != Packet.Sound;
                var removable = policy == Policy.Remove && packet == Packet.Sound;
                try
                {
                    PdfUaClaimGuard.Apply(store, wholeFile, report, CancellationToken.None);
                    return checkedSave
                        ? removable && !PdfUaClaimGuard.IsClaimed(store) && report!.UaClaim is { Removed: true }
                        : PdfUaClaimGuard.IsClaimed(store);
                }
                catch (PdfException exception)
                {
                    return checkedSave && !removable && exception.Error == PdfError.ClaimUnmet;
                }
            },
            iter: Samples);

    /// <summary>A repair made while the caller's transaction is open is left for the caller to commit.</summary>
    [Test]
    public void RepairsJoinAnOpenTransaction() =>
        Gen.Int[1, LastPart].Sample(
            static part =>
            {
                using var store = StoreOpening.Open(Build(part), null);
                using var outer = StoreTransactions.BeginTransaction(store, "Save");
                var report = new PdfSaveReport { UnmetUaClaim = PdfUaUnmetClaimAction.RemoveClaim };
                PdfUaClaimGuard.Apply(store, true, report, CancellationToken.None);
                return outer.IsOpen && report.UaClaim is { Removed: true };
            },
            iter: LastPart);

    /// <summary>A claim is only read from a packet that decodes to something.</summary>
    [Test]
    public void EmptyPacketsClaimNothing() =>
        Gen.Bool.Sample(static filtered =>
        {
            var metadata = filtered ? MiniPdf.Stream("/Type /Metadata /Subtype /XML /Filter /FlateDecode", string.Empty) : MiniPdf.Stream("/Type /Metadata /Subtype /XML", string.Empty);
            var file = MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R /Metadata 3 0 R >>", "<< /Type /Pages /Count 0 /Kids [] >>", metadata);
            using var store = StoreOpening.Open(file, null);
            return !PdfUaClaimGuard.IsClaimed(store);
        });

    /// <summary>Makes the caller's changes before the save.</summary>
    /// <param name="store">The document.</param>
    /// <param name="packet">How the claim is held.</param>
    /// <param name="edited">Whether an object was changed.</param>
    private static void Prepare(PdfObjectStore store, Packet packet, bool edited)
    {
        if (packet == Packet.Cut)
        {
            var text = Claim(1);
            var stream = new PdfStream(new(store, 0), Encoding.ASCII.GetBytes(text[..text.IndexOf("</rdf:RDF>", StringComparison.Ordinal)]));
            StoreEditing.Replace(store, new(MetadataNumber, 0), PdfValue.FromStream(stream));
        }
        else if (packet == Packet.Direct)
        {
            var catalog = store.Catalog.Clone();
            catalog.Set(KnownName.Metadata, PdfValue.FromStream(new(new(store, 0), Encoding.ASCII.GetBytes(Claim(1)))));
            StoreEditing.Replace(store, new(1, 0), PdfValue.FromDictionary(catalog));
        }

        if (edited)
        {
            _ = StoreEditing.Add(store, PdfValue.FromInteger(1));
        }
    }

    /// <summary>Writes a metadata packet naming a PDF/UA part.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The packet.</returns>
    private static string Claim(int part) => PacketText.Replace("{part}", part.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Builds a two page file that claims PDF/UA and breaks many of its rules.</summary>
    /// <param name="part">The claimed part.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(int part) => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R /Metadata 7 0 R /MarkInfo << /Suspects true >> /AcroForm << /Fields [] /XFA [] >> /NeedsRendering true >>",
        "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 5 0 R /Resources << /Font << /F1 6 0 R >> /XObject << /X1 8 0 R >> >> /Annots [9 0 R 10 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 5 0 R /Resources << /Font << /F1 6 0 R >> >> >>",
        MiniPdf.Stream(string.Empty, "BT /F1 12 Tf 10 10 Td (Untagged) Tj ET /X1 Do"),
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        MiniPdf.Stream("/Type /Metadata /Subtype /XML", Claim(part)),
        MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Ref << /F (other.pdf) /Page 0 >>", "q Q"),
        "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /A << /S /URI /URI (x) /IsMap true >> >>",
        "<< /Type /Annot /Subtype /TrapNet /Rect [0 0 100 100] >>");
}
