// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks view selectors, activation flags and embedded assets while reading rich media and 3D annotations.</summary>
public sealed class PdfDocumentMedia3DFuzzTests
{
    /// <summary>The annotation dictionary in the fixture.</summary>
    private const int Annotation = 4;

    /// <summary>The embedded Unicode file object.</summary>
    private const int UnicodeFile = 6;

    /// <summary>Indirect 3D references and direct streams describe the same views; named and numeric default selectors stay distinct.</summary>
    [Test]
    public void ThreeDimensionalViewsRetainTheirSelectors() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (wrapped, numeric, detailed) =>
        {
            const string view = "<< /XN (Top) /MS /M /P << /Subtype /O >> /BG << /C [0 1 0] >> /RM << /Subtype /Solid >> /LS << /Subtype /Day >> /NA [<< >>] /SA [<< >>] >>";
            var activation = detailed ? "/A /PV /D /PC /AIS /L /DIS /I /TB false /NP true" : string.Empty;
            using var doc = StructureDocuments.Open(
                string.Empty,
                $"<< /3DD {(wrapped ? "<< /3DD 5 0 R >>" : "5 0 R")} /3DA << {activation} >> /3DV {(detailed ? view : "/F")} >>",
                MiniPdf.Stream($"/Subtype /U3D /DV {(numeric ? "0" : "/F")} /VA [null {view} << >>]", string.Empty));
            var annotation = PdfDocumentMedia3D.Read3D(doc, StructureDocuments.Dictionary(doc, Annotation));
            var stream = annotation.Stream!;
            var first = stream.Views[0];
            var empty = PdfDocumentMedia3D.Read3D(doc, new(doc.Objects));
            return stream.Views.Length == 1 + 1 && first.ExternalName == "Top" && first.Background.SequenceEqual([0D, 1D, 0D])
                && first.Lighting == "Day" && first.Projection == "O" && first.RenderMode == "Solid" && first.CrossSectionCount == 1 && first.NodeCount == 1
                && stream.Views[1].Background.Length == 0 && stream.DefaultViewIndex == (numeric ? 0 : null) && stream.DefaultViewSelector == (numeric ? null : "F")
                && annotation.InitialViewSelector == (detailed ? null : "F") && annotation.Activation!.ShowNavigator == detailed && annotation.Activation.ShowToolbar != detailed
                && empty.Activation is null && empty.Stream is null && empty.InitialView is null;
        });

    /// <summary>Rich media asset names are kept even without a file; Unicode file references take precedence over the legacy file.</summary>
    [Test]
    public void AssetAndConfigurationListsRetainOnlyUsableEntries() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (unicode, configured, settings) =>
        {
            var files = unicode ? "/UF 6 0 R /F 5 0 R" : "/F 5 0 R";
            var rich = configured ? "/Configurations [null << /Instances [null << /Asset (a) >>] >> << >>] /Views [<< >>]" : string.Empty;
            using var doc = StructureDocuments.Open(
                string.Empty,
                $"<< /RichMediaContent << /Assets << /Names [(a) << /EF << {files} >> >> (b) null (c) << >>] >> {rich} >> "
                + $"/RichMediaSettings << {(settings ? "/Activation << /Condition /PO >> /Deactivation << /Condition /PC >>" : string.Empty)} >> >>",
                MiniPdf.Stream(string.Empty, "legacy"),
                MiniPdf.Stream(string.Empty, "unicode"));
            var media = PdfDocumentMedia3D.ReadRichMedia(doc, StructureDocuments.Dictionary(doc, Annotation));
            var empty = PdfDocumentMedia3D.ReadRichMedia(doc, new(doc.Objects));
            var first = media.Assets.Single(static asset => asset.Name == "a").Data!;
            return media.ViewCount == (configured ? 1 : 0) && media.ActivationCondition == (settings ? "PO" : null) && media.DeactivationCondition == (settings ? "PC" : null)
                && media.Assets.Where(static asset => asset.Name != "a").All(static asset => asset.Data is null)
                && ReferenceEquals(first, StoreReading.GetObject(doc.Objects, new(unicode ? UnicodeFile : Annotation + 1, 0)).AsStream())
                && (configured ? media.Configurations[0].Instances.Single().Subtype.Length == 0 : media.Configurations.Length == 0)
                && empty.Configurations.Length == 0 && empty.ActivationCondition is null && empty.ViewCount == 0;
        });
}
