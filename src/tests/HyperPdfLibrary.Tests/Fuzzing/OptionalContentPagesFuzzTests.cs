// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks layer discovery in shared form resources, image resources and annotation memberships.</summary>
public sealed class OptionalContentPagesFuzzTests
{
    /// <summary>The number of the first optional content group.</summary>
    private const int DirectGroup = 4;

    /// <summary>The number of generated pages.</summary>
    private const int Samples = 32;

    /// <summary>Form resource nesting stops at the drawing depth limit while local image and annotation memberships remain discoverable.</summary>
    [Test]
    public void FollowsOnlyReachableResources() =>
        Gen.Int[0, PdfLimits.MaxDrawDepth].Sample(
            static depth =>
            {
                const string form = "/Subtype /Form /Resources";
                const int firstForm = DirectGroup + 3;
                List<string> objects = ["<< /Type /OCG /Name (Direct) >>", "<< /Type /OCG /Name (Nested) >>", MiniPdf.Stream("/Subtype /Image /OC 4 0 R", string.Empty)];
                for (var i = 0; i < depth; i++)
                {
                    objects.Add(MiniPdf.Stream($"{form} << /XObject << /Next {firstForm + i + 1} 0 R >> >>", string.Empty));
                }

                objects.Add(MiniPdf.Stream($"{form} << /Properties << /Member << /OCGs 5 0 R >> >> /XObject << /Shared 7 0 R >> >>", string.Empty));
                using var document = StructureDocuments.OpenPage(
                    string.Empty,
                    "/Resources << /XObject << /Image 6 0 R /Form 7 0 R /Copy 7 0 R /Ignored 1 >> >> /Annots [<< /OC [4 0 R] >> null]",
                    [.. objects]);
                var ids = OptionalContentPages.Collect(document.Objects, PdfDocumentPages.GetPage(document, 0));
                return depth + 1 < PdfLimits.MaxDrawDepth ? ids.SetEquals([DirectGroup, DirectGroup + 1]) : ids.SetEquals([DirectGroup]);
            },
            iter: Samples);
}
