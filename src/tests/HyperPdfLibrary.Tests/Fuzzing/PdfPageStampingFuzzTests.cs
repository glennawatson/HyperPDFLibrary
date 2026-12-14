// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Stamps a form on pages with every kind of resource dictionary and checks the drawing and the names it takes.</summary>
public sealed class PdfPageStampingFuzzTests
{
    /// <summary>The object number of the stamped form.</summary>
    private const int FormNumber = 4;

    /// <summary>The object number of the graphics state.</summary>
    private const int StateNumber = 5;

    /// <summary>The operator that ends marked content.</summary>
    private const string EndMarked = "EMC";

    /// <summary>The resources already using the first stamp names.</summary>
    private const string Occupied = " /XObject << /HpForm0 4 0 R >> /ExtGState << /HpState0 5 0 R >>";

    /// <summary>A catalog of a page tree with no pages.</summary>
    private const string PlainCatalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>Where the page's resources come from.</summary>
    private enum ResourceSource
    {
        /// <summary>No resources at all.</summary>
        None = 0,

        /// <summary>Inherited from the page tree.</summary>
        Inherited = 1,

        /// <summary>The page's own.</summary>
        Own = 2,
    }

    /// <summary>The form is drawn under a name no other resource uses, and marked only as asked.</summary>
    [Test]
    public void DrawsTheFormWithoutReplacingResources() =>
        Gen.Select(Gen.Enum<ResourceSource>(), Gen.Enum<PdfStampMarking>(), Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (resources, marking, behind, translucent, occupied) =>
            {
                using var document = PdfDocumentReader.Open(Build(resources, occupied), null);
                using var transaction = PdfDocumentEditing.BeginEdit(document, "Stamp");
                var page = PdfDocumentPages.GetPage(document, 0);
                var copy = page.Dictionary.Clone();
                var state = translucent ? new PdfObjectId(StateNumber, 0) : default;
                PdfPageStamping.Stamp(document, transaction, page, copy, new(new(FormNumber, 0), Matrix3x2.Identity, behind, state, marking));
                var taken = resources != ResourceSource.None && occupied;
                return NamesAreFree(document.Objects, copy, taken) && Drawn(copy, marking, translucent, taken);
            });

    /// <summary>A tagged document marks a stamp as a watermark or an artifact; an untagged one leaves it unmarked.</summary>
    [Test]
    public void MarkingFollowsTheStructureTree() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (tagged, watermark) =>
        {
            var catalog = tagged ? "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 3 0 R >>" : PlainCatalog;
            using var document = PdfDocumentReader.Open(MiniPdf.Build(catalog, "<< /Type /Pages /Count 0 /Kids [] >>", "<< /Type /StructTreeRoot >>"), null);
            var whenTagged = watermark ? PdfStampMarking.Watermark : PdfStampMarking.Artifact;
            return PdfStampConformance.GetMarking(document, watermark) == (tagged ? whenTagged : PdfStampMarking.None);
        });

    /// <summary>Builds a one-page file with its resources in the chosen place.</summary>
    /// <param name="resources">Where the resources are.</param>
    /// <param name="occupied">Whether the first stamp names are taken.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(ResourceSource resources, bool occupied)
    {
        var entry = $" /Resources <<{(occupied ? Occupied : string.Empty)} >>";
        var own = resources == ResourceSource.Own ? entry : string.Empty;
        var inherited = resources == ResourceSource.Inherited ? entry : string.Empty;
        return MiniPdf.Build(
            PlainCatalog,
            $"<< /Type /Pages /Count 1 /Kids [3 0 R]{inherited} >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10]{own} >>",
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "0 0 1 1 re f"),
            "<< /Type /ExtGState /ca 0.5 >>");
    }

    /// <summary>Checks the form was added under the first name not already used.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="page">The stamped page dictionary.</param>
    /// <param name="taken">Whether the first name was already taken.</param>
    /// <returns><see langword="true"/> when the form has a free name.</returns>
    private static bool NamesAreFree(PdfObjectStore store, PdfDictionary page, bool taken)
    {
        var forms = page.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.XObject)!;
        var name = store.Names.Intern(taken ? "HpForm1" : "HpForm0");
        return forms.GetRaw(name).AsReference().Number == FormNumber && forms.Count == (taken ? 1 + 1 : 1);
    }

    /// <summary>Checks the operators that draw the form.</summary>
    /// <param name="page">The stamped page dictionary.</param>
    /// <param name="marking">The marking asked for.</param>
    /// <param name="translucent">Whether a graphics state was asked for.</param>
    /// <param name="taken">Whether the first names were already taken.</param>
    /// <returns><see langword="true"/> when the page draws the form as asked.</returns>
    private static bool Drawn(PdfDictionary page, PdfStampMarking marking, bool translucent, bool taken)
    {
        var text = new StringBuilder();
        var contents = page.GetArray(KnownName.Contents)!;
        for (var i = 0; i < contents.Count; i++)
        {
            _ = text.Append(Encoding.ASCII.GetString(contents.Get(i).AsStream()!.DecodeToArray(CancellationToken.None)));
        }

        var written = text.ToString();
        var suffix = taken ? "1" : "0";
        var usesState = written.Contains($"/HpState{suffix} gs", StringComparison.Ordinal);
        return Marked(written, marking) && usesState == translucent && written.Contains($"/HpForm{suffix} Do", StringComparison.Ordinal);
    }

    /// <summary>Checks the marked content around the drawing.</summary>
    /// <param name="written">The page's operators.</param>
    /// <param name="marking">The marking asked for.</param>
    /// <returns><see langword="true"/> when the drawing is marked as asked.</returns>
    private static bool Marked(string written, PdfStampMarking marking)
    {
        if (marking == PdfStampMarking.None)
        {
            return !written.Contains(EndMarked, StringComparison.Ordinal);
        }

        var start = marking == PdfStampMarking.Artifact ? "/Artifact BMC" : "/Artifact <</Type /Pagination /Subtype /Watermark>> BDC";
        return written.Contains(start, StringComparison.Ordinal) && written.Contains(EndMarked, StringComparison.Ordinal);
    }
}
