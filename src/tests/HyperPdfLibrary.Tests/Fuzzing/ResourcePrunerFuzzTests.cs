// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the liveness of named resources in page content.</summary>
public sealed class ResourcePrunerFuzzTests
{
    /// <summary>Unused entries in the graphics state, form, font and property dictionaries.</summary>
    private const int Unused = 4;

    /// <summary>The number of combinations of operators and resource scopes.</summary>
    private const int Samples = 32;

    /// <summary>A dangling XObject name has no inherited resources, so it cannot keep unused property entries alive.</summary>
    [Test]
    public void MissingXObjectTablesDoNotBlockCleanup() =>
        Gen.Bool.Sample(
            static table =>
            {
                var pdf = new RenderTestPdf(1, 1) { Content = "/Missing Do", Resources = table ? "/Properties << /Unused << >> >> /XObject << >>" : "/Properties << /Unused << >> >>" };
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var tally = new RedactionTally();
                ResourcePruner.Prune(document, 0, tally);
                return tally.ResourcesRemoved == 1;
            },
            iter: Samples);

    /// <summary>A form without resources inherits the page's tables. Otherwise only names referenced by page operators survive.</summary>
    [Test]
    public void KeepsNamesUsedByThePageOrAnInheritingForm() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (inherit, point, unused) =>
            {
                var pdf = new RenderTestPdf(1, 1);
                var form = pdf.AddStream($"/Subtype /Form /BBox [0 0 1 1] {(inherit ? string.Empty : "/Resources << >>")}", string.Empty);
                var spare = unused ? "/Unused << >>" : string.Empty;
                pdf.Resources = $"/Font << /F << >> {spare} >> /XObject << /Form {form} 0 R {spare} >> /ExtGState << /G << >> {spare} >> /Properties << /P << >> {spare} >>";
                pdf.Content = $"q /G gs /Form Do BT /F 1 Tf ET /Span /P {(point ? "DP" : "BDC EMC")} Q";
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var tally = new RedactionTally();
                ResourcePruner.Prune(document, 0, tally);
                var page = PdfPageAnnotations.GetPageDictionary(document.Objects, PdfDocumentPages.GetPage(document, 0));
                var resources = page.GetDictionary(KnownName.Resources)!;
                return tally.ResourcesRemoved == (unused && !inherit ? Unused : 0)
                    && resources.GetDictionary(KnownName.Properties)!.ContainsKey(document.Objects.Names.Intern("P"u8))
                    && resources.GetDictionary(KnownName.Properties)!.ContainsKey(document.Objects.Names.Intern("Unused"u8)) == (unused && inherit);
            },
            iter: Samples);
}
