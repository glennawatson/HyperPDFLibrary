// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks optional content configurations and membership decisions against a two-switch model.</summary>
public sealed class PdfOptionalContentFuzzTests
{
    /// <summary>The first and second groups are consecutive indirect objects.</summary>
    private const int FirstGroup = 4;

    /// <summary>The first object holding a membership dictionary.</summary>
    private const int FirstMembership = FirstGroup + 2;

    /// <summary>The number of generated switch settings.</summary>
    private const int Samples = 32;

    /// <summary>The number of workers reading and changing one radio-button configuration.</summary>
    private const int Workers = 4;

    /// <summary>The number of nested logical operations in a deep but finite expression.</summary>
    private const int ExpressionLevels = 20;

    /// <summary>Unknown, direct and non-view groups remain visible even when every configured group is hidden.</summary>
    [Test]
    public void EvaluatesOnlyKnownViewGroups() =>
        Gen.Byte.Sample(
            static offset =>
            {
                using var document = StructureDocuments.Open(
                    "/OCProperties << /OCGs [4 0 R] /D << /BaseState /OFF >> >>",
                    "<< /Type /OCG /Intent /Design >>",
                    "<< /Type /OCG >>");
                var content = PdfDocumentLayers.GetOptionalContent(document);
                var group = Ref(FirstGroup);
                var direct = PdfValue.FromDictionary(new(null));
                var expression = group;
                for (var i = 0; i < ExpressionLevels + (offset % Workers); i++)
                {
                    expression = PdfValue.FromArray(new(null, [PdfValue.FromName(KnownName.And), expression]));
                }

                var membership = new PdfDictionary(null);
                membership.Set(KnownName.VE, expression);
                return content.IsVisible(group) && content.IsVisible(Ref(FirstGroup + 1)) && content.IsVisible(direct)
                    && content.IsVisible(PdfValue.FromInteger(offset)) && content.IsVisible(PdfValue.FromDictionary(membership));
            },
            iter: Samples);

    /// <summary>Layer snapshots and membership checks must never observe both radio buttons on at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ConcurrentChangesPreserveRadioGroupExclusivity() =>
        Gen.Byte.SampleAsync(
            static async offset =>
            {
                using var document = Open("/OFF [5 0 R] /RBGroups [null [8 0 R] [4 0 R 5 0 R 9 0 R]]", "<< /Type /OCMD /P /AllOn /OCGs [4 0 R 5 0 R] >>");
                using var budget = FuzzInputs.Budget();
                var content = PdfDocumentLayers.GetOptionalContent(document);
                var membership = Ref(FirstMembership);
                var jobs = Enumerable.Range(0, Workers).Select(worker => Task.Run(
                    () =>
                    {
                        for (var i = 0; i < FuzzInputs.MaximumBytes; i++)
                        {
                            budget.Token.ThrowIfCancellationRequested();
                            _ = content.SetVisible(FirstGroup + ((i + worker + offset) & 1), true);
                            if (content.IsVisible(membership) || content.Layers.Count(static layer => layer.IsVisible) != 1)
                            {
                                return false;
                            }
                        }

                        return true;
                    },
                    budget.Token));
                var results = await Task.WhenAll(jobs);
                await Assert.That(Array.TrueForAll(results, static consistent => consistent)).IsTrue();
            },
            iter: Workers);

    /// <summary>Every combination of switch settings is interpreted consistently by policies and visibility expressions.</summary>
    [Test]
    public void MembershipDecisionsFollowTheSwitches() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (first, second) =>
            {
                using var document = Open(
                    "/BaseState /OFF",
                    "<< /OCGs [4 0 R null 5 0 R] /P /AnyOn >>",
                    "<< /OCGs [4 0 R 5 0 R] /P /AllOn >>",
                    "<< /OCGs [4 0 R 5 0 R] /P /AnyOff >>",
                    "<< /OCGs [4 0 R 5 0 R] /P /AllOff >>",
                    "<< /OCGs 4 0 R >>",
                    "<< /Type /OCMD /OCGs 1 >>",
                    "<< /Type /OCMD /OCGs [] >>",
                    "<< /VE [/And 4 0 R [/Not 5 0 R]] >>",
                    "<< /VE [/Or 4 0 R 5 0 R] >>",
                    "<< /OCGs [4 0 R 5 0 R] /P /Unknown >>");
                var content = new PdfOptionalContent(document.Objects);
                _ = content.SetVisible(FirstGroup, first);
                _ = content.SetVisible(FirstGroup + 1, second);
                bool[] expected = [first || second, first && second, !first || !second, !first && !second, first, true, true, first && !second, first || second, first || second];
                for (var i = 0; i < expected.Length; i++)
                {
                    var membership = Ref(FirstMembership + i);
                    if (content.IsVisible(membership) != expected[i] || content.IsShownFor(membership, PdfOptionalContentEvent.View) != expected[i])
                    {
                        return false;
                    }
                }

                var version = content.Version;
                var snapshot = content.Layers;
                if (!ReferenceEquals(snapshot, content.GetCurrentSnapshot()) || content.ReadVisibility(Ref(FirstGroup), -1, 0) != first
                    || content.ReadVisibility(Ref(FirstGroup + 1), -1, 1) != second)
                {
                    return false;
                }

                var changed = content.ResetToDefault();
                return changed == (first || second) && content.Version == version + (changed ? 1 : 0)
                    && snapshot[0].IsVisible == first && snapshot[1].IsVisible == second && !content.ResetToDefault()
                    && !content.SetVisible(int.MaxValue, true) && !content.Layers[0].IsVisible;
            },
            iter: Samples);

    /// <summary>Changing configuration replaces the event and zoom decisions, without changing the groups named on the page.</summary>
    [Test]
    public void SwitchingConfigurationRestoresItsUsageRules() =>
        Gen.Byte.Sample(
            static magnification =>
            {
                using var document = Open(
                    "/ListMode /VisiblePages /Locked [5 0 R] /AS [<< /Event /View /Category [/Zoom] /OCGs [4 0 R] >> "
                    + "<< /Event /Print /Category [/Print] /OCGs [4 0 R] >> << /Event /Export /Category [/Export] /OCGs [4 0 R] >>]");
                var content = PdfDocumentLayers.GetOptionalContent(document);
                var group = Ref(FirstGroup);
                var pageIds = content.GetLayerIdsOnPage(PdfDocumentPages.GetPage(document, 0));
                if (!content.HasLayers || !content.IsLocked(FirstGroup + 1) || content.SetVisible(FirstGroup + 1, false)
                    || content.IsPrinted(group) || content.IsExported(group) || content.IsVisibleAt(group, magnification) != (magnification >= 1)
                    || content.GetZoomClass(magnification) != (magnification >= 1 ? 1 : 0) || content.ListMode != PdfLayerListMode.VisiblePages
                    || !pageIds.Order().SequenceEqual([FirstGroup, FirstGroup + 1]))
                {
                    return false;
                }

                return !content.SelectConfiguration(1) && !content.SelectConfiguration(int.MaxValue) && content.SelectConfiguration(0)
                    && content.ActiveConfiguration == 0 && content.Configurations.Single(static c => c.IsActive).Name == "Alternate"
                    && !content.IsVisible(group) && content.SelectConfiguration(PdfLayerConfiguration.DefaultIndex)
                    && content.Tree.Count == content.Layers.Count && content.IsVisible(group);
            },
            iter: Samples);

    /// <summary>Makes a reference to a group or membership dictionary.</summary>
    /// <param name="id">The indirect object number.</param>
    /// <returns>The reference.</returns>
    private static PdfValue Ref(int id) => PdfValue.FromReference(new(id, 0));

    /// <summary>Opens a page with two groups, usage rules for the first and alternate configurations.</summary>
    /// <param name="configuration">The default configuration's entries.</param>
    /// <param name="memberships">Additional indirect objects.</param>
    /// <returns>The opened document.</returns>
    private static PdfDocument Open(string configuration, params string[] memberships) => PdfDocumentReader.Open(
        MiniPdf.Build(
        [
            $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R 5 0 R] /D << {configuration} >> /Configs [<< /Name (Alternate) /BaseState /OFF >> << /Intent [/Design] >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Properties << /One 4 0 R >> >> /Annots [null << /OC << /Type /OCMD /VE [/And 5 0 R] >> >>] >>",
            "<< /Type /OCG /Name (One) /Usage << /Zoom << /min 1 >> /Print << /PrintState /OFF >> /Export << /ExportState /OFF >> >> >>",
            "<< /Type /OCG /Name (Two) >>",
            .. memberships,
        ]),
        null);
}
