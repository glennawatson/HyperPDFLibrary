// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks whether unknown filters hide page contents, forms or embedded font programs.</summary>
public sealed class PdfUnreadableStreamsFuzzTests
{
    /// <summary>The stream reference used by each generated resource.</summary>
    private const string StreamReference = "4 0 R";

    /// <summary>The same filter has the same result on a single content stream and in a contents array.</summary>
    [Test]
    public void ContentsRecogniseOnlyUnknownFilters() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (array, unknown) =>
        {
            var value = array ? $"[0 {StreamReference}]" : StreamReference;
            using var document = StructureDocuments.OpenPage(string.Empty, $"/Contents {value}", MiniPdf.Stream(Filter(unknown), string.Empty));
            return PdfUnreadableStreams.Exists(document, 0) == unknown && !PdfUnreadableStreams.Exists(document, -1);
        });

    /// <summary>The font file filters are checked in a simple font and in each descendant of a composite font.</summary>
    [Test]
    public void FontProgramFilterIsFoundInEitherDescriptor() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (descendant, unknown) =>
        {
            foreach (var key in new[] { "FontFile", "FontFile2", "FontFile3" })
            {
                var font = $"/FontDescriptor << /{key} {StreamReference} >>";
                var entry = descendant ? $"/DescendantFonts [null << >> << {font} >>]" : font;
                var resources = $"/Resources << /Font << /Bad 0 /Empty << >> /Face << {entry} >> >> >>";
                using var document = StructureDocuments.OpenPage(string.Empty, resources, MiniPdf.Stream(Filter(unknown), string.Empty));
                if (PdfUnreadableStreams.Exists(document, 0) != unknown)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Only a form is followed, and a form that refers back to itself does not keep the walk running.</summary>
    [Test]
    public void FormTraversalStopsAtItsDepthLimit() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (nested, form, unknown) =>
        {
            var names = nested ? "/Loop 4 0 R /Child 5 0 R" : "/Loop 4 0 R";
            var outer = MiniPdf.Stream($"/Subtype /Form /Resources << /XObject << {names} >> >>", string.Empty);
            var inner = MiniPdf.Stream($"/Subtype /{(form ? "Form" : "Image")} {Filter(unknown)}", string.Empty);
            using var document = StructureDocuments.OpenPage(string.Empty, "/Resources << /XObject << /Invalid 1 /Outer 4 0 R >> >>", outer, inner);
            return PdfUnreadableStreams.Exists(document, 0) == (nested && form && unknown);
        });

    /// <summary>Chooses a filter without decoding the stream.</summary>
    /// <param name="unknown">Whether the filter is unknown.</param>
    /// <returns>The stream dictionary entry.</returns>
    private static string Filter(bool unknown) => unknown ? "/Filter /PrivateFilter" : "/Filter /FlateDecode";
}
