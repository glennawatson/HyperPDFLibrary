// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks what composing writes besides the page content: plans, block positions, form fields, layers, parts, files and stationery.</summary>
public sealed partial class PdfComposerTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The id of the block whose place is captured.</summary>
    private const string BlockId = "summary";

    /// <summary>The name of the layer.</summary>
    private const string LayerName = "draft";

    /// <summary>The number of layers in the nested chain, more than the order nests.</summary>
    private const int DeepLayers = 40;

    /// <summary>The name of the layer nested in the first.</summary>
    private const string ChildLayer = "notes";

    /// <summary>The number of pages of the two-page tests, and the page the captured block lands on.</summary>
    private const int TwoPages = 2;

    /// <summary>The number of check boxes in the form test.</summary>
    private const int CheckBoxes = 2;

    /// <summary>Planning lays the document out and reports its page count without adding a page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PlansAddNoPages()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("one"), PdfPageBreak.Instance, PdfParagraph.Of("two"));

        var report = PdfComposer.Plan(creator, composition, null, CancellationToken.None);

        await Assert.That(report.PageCount).IsEqualTo(TwoPages);
        await Assert.That(creator.PageCount).IsEqualTo(0);
    }

    /// <summary>Captured layout says which page and box a block with an id landed in.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LayoutCaptureFindsBlocks()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("intro"), PdfPageBreak.Instance, PdfParagraph.Of("total") with { Id = BlockId });

        var report = PdfComposer.Plan(creator, composition, new() { CaptureLayout = true }, CancellationToken.None);
        var block = report.Blocks.Single(static b => b.Id == BlockId);

        await Assert.That(block.FirstPage).IsEqualTo(TwoPages);
        await Assert.That(block.Fragments[0].Bounds.Height).IsGreaterThan(0F);
    }

    /// <summary>A cancelled token stops the layout.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsTheLayout()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("one"));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(() => PdfComposer.Plan(creator, composition, null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Form controls in the text become fields with a widget each once the composed document is opened.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FormControlsBecomeFields()
    {
        var creator = CompositionKit.CreateCreator(false);
        var paragraph = PdfParagraph.Of(
            new PdfRun("Name "),
            new PdfFormField(PdfFieldType.Text, "name"),
            new PdfRun(" Agree "),
            new PdfFormField(PdfFieldType.CheckBox, "agree"),
            new PdfRun(" Again "),
            new PdfFormField(PdfFieldType.CheckBox, "agree"));
        var (pdf, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, paragraph), null);

        using var document = PdfDocumentReader.Open(pdf, null);
        var fields = PdfComposer.AddFormFields(document, report, CancellationToken.None);

        await Assert.That(report.FormWidgets.Count).IsEqualTo(CheckBoxes + 1);
        await Assert.That(fields.Length).IsEqualTo(CheckBoxes);
    }

    /// <summary>Radio buttons of one name become one field whose value is the checked button's export value, or its place when it has none.</summary>
    /// <param name="exportValue">The checked button's export value, or <see langword="null"/>.</param>
    /// <param name="expected">The field's expected value.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("yes", "yes")]
    [Arguments(null, "Choice2")]
    public async Task RadioButtonsTakeTheCheckedValue(string? exportValue, string expected)
    {
        var creator = CompositionKit.CreateCreator(true);
        var paragraph = PdfParagraph.Of(
            new PdfFormField(PdfFieldType.RadioButton, "pick") { ExportValue = "no" },
            new PdfRun(" or "),
            new PdfFormField(PdfFieldType.RadioButton, "pick") { ExportValue = exportValue, IsChecked = true },
            new PdfRun(" Name "),
            new PdfFormField(PdfFieldType.Text, "name") { Value = "Ann" });
        var (pdf, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, paragraph), null);

        using var document = PdfDocumentReader.Open(pdf, null);
        var fields = PdfComposer.AddFormFields(document, report, CancellationToken.None);

        await Assert.That(fields.Length).IsEqualTo(TwoPages);
        await Assert.That(report.FormWidgets.Count).IsEqualTo(CheckBoxes + 1);
        await Assert.That(ComposedFormFields.CreateDefinitions(report).Single(static d => d.Type == PdfFieldType.RadioButton).Value).IsEqualTo(expected);
    }

    /// <summary>Print-only form controls are drawn but make no widgets.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PrintOnlyControlsMakeNoWidgets()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfFormField(PdfFieldType.Text, "name")));

        var (_, report) = await CompositionKit.WriteAsync(creator, composition, new() { FormControls = PdfFormControlMode.PrintOnly });

        await Assert.That(report.FormWidgets.Count).IsEqualTo(0);
    }

    /// <summary>Blocks on a defined layer write optional content properties, and a block on an unknown layer is reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LayersAreWritten()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("draft note") with { Layer = LayerName }, PdfParagraph.Of("lost") with { Layer = "missing" })
            with { Layers = [new(LayerName) { Title = "Draft" }] };

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(document.Objects.Catalog!.ContainsKey(KnownName.OCProperties)).IsTrue();
        await Assert.That(report.Diagnostics.Count).IsGreaterThan(0);
    }

    /// <summary>
    /// Layers write their usage, hidden and locked states, nesting and automatic states; a blank or repeated name is reported,
    /// a block on a layer that was not made is drawn plainly, and a PDF/UA document leaves the automatic states out.
    /// </summary>
    /// <param name="ua">Whether the document claims PDF/UA.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LayerSettingsAreWritten(bool ua)
    {
        var creator = new PdfDocumentCreator(new() { Title = "Layers", Language = "en", Tagged = true, UaClaim = ua ? PdfUaConformance.Part1 : PdfUaConformance.None });
        PdfLayerDefinition[] layers =
        [
            new(LayerName) { IsVisible = false, IsLocked = true, Usage = new() { ViewState = true, PrintState = false, ExportState = true, Creator = "Tester" } },
            new(ChildLayer) { Parent = LayerName, Usage = new() { PrintState = true, Creator = "Tester", CreatorSubtype = "Technical" } },
            new(LayerName) { Parent = LayerName, Usage = new() { ViewState = true } },
            new(" "),
        ];
        PdfBlock[] blocks = [PdfParagraph.Of("child note") with { Layer = ChildLayer }, PdfParagraph.Of("blank") with { Layer = " " }];
        var composition = CompositionKit.Compose(creator, PageHeight, blocks) with { Layers = layers };

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);
        var names = document.Objects.Names;
        var properties = document.Objects.Catalog!.GetDictionary(names.Intern("OCProperties"u8))!;
        var configuration = properties.GetDictionary(names.Intern("D"u8))!;

        await Assert.That(properties.GetArray(names.Intern("OCGs"u8))!.Count).IsEqualTo(TwoPages);
        await Assert.That(configuration.GetArray(names.Intern("Locked"u8))!.Count).IsEqualTo(1);
        await Assert.That(configuration.GetArray(names.Intern("OFF"u8))!.Count).IsEqualTo(1);
        await Assert.That(configuration.ContainsKey(names.Intern("AS"u8))).IsNotEqualTo(ua);
        await Assert.That(report.Diagnostics.Count(static d => d.Issue == PdfComposeIssue.DuplicateTarget)).IsEqualTo(TwoPages);
        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.ProfileRestriction)).IsEqualTo(ua);
    }

    /// <summary>A long chain of nested layers is written, with the deepest left out of the order.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DeeplyNestedLayersAreWritten()
    {
        var creator = CompositionKit.CreateCreator(false);
        var layers = Enumerable.Range(0, DeepLayers).Select(static i => new PdfLayerDefinition($"layer {i}") { Parent = i == 0 ? null : $"layer {i - 1}" }).ToArray();
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("deep")) with { Layers = layers };

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);
        var names = document.Objects.Names;
        var properties = document.Objects.Catalog!.GetDictionary(names.Intern("OCProperties"u8))!;

        await Assert.That(properties.GetArray(names.Intern("OCGs"u8))!.Count).IsEqualTo(DeepLayers);
    }

    /// <summary>Files given to a block are associated with its structure element in a tagged document, and with the page otherwise.</summary>
    /// <param name="tagged">Whether the document is tagged.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BlockFilesAreAssociated(bool tagged)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        var data = new PdfAttachmentSpec("block.csv", "a,b\n"u8.ToArray()) { MimeType = "text/csv" };
        var framed = new PdfFrame([PdfParagraph.Of("framed")]) { Id = BlockId, AssociatedFiles = [data] };
        var composition = CompositionKit.Compose(creator, PageHeight, PdfCaption.Figure(framed, "Framed"));

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, new() { CaptureLayout = true });
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(document.Objects.Catalog!.ContainsKey(KnownName.AF)).IsFalse();
        await Assert.That(report.FindBlock(BlockId)!.Fragments[0].Bounds.Height).IsGreaterThan(0F);
        await Assert.That(System.Text.Encoding.Latin1.GetString(pdf)).Contains("block.csv");
    }

    /// <summary>Sections with document parts write a part hierarchy.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DocumentPartsAreWritten()
    {
        var creator = CompositionKit.CreateCreator(false);
        var styles = CompositionKit.CreateStyles(creator);
        var first = new PdfSection([PdfParagraph.Of("Letter to Ann")]) { Setup = CompositionKit.CreateSetup(PageHeight), DocumentPart = PdfDocumentPartSpec.Of("ann") };
        var second = new PdfSection([PdfParagraph.Of("Letter to Bo")]) { Setup = CompositionKit.CreateSetup(PageHeight), DocumentPart = PdfDocumentPartSpec.Of("bo") };
        var composition = new PdfComposition(styles, [first, second]) { DocumentPartLevels = ["Recipient"] };

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(document.Objects.Catalog!.ContainsKey(document.Objects.Names.Intern("DPartRoot"u8))).IsTrue();
    }

    /// <summary>Files given to the composition are embedded and associated with the document.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task AssociatedFilesAreEmbedded()
    {
        var creator = CompositionKit.CreateCreator(false);
        var data = new PdfAttachmentSpec("data.csv", "a,b\n1,2\n"u8.ToArray()) { MimeType = "text/csv" };
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("report")) with { AssociatedFiles = [data] };

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(document.Objects.Catalog!.ContainsKey(KnownName.AF)).IsTrue();
    }

    /// <summary>Stationery from another document is drawn behind every page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task StationeryIsDrawnBehindPages()
    {
        var letterhead = CompositionKit.CreateCreator(false);
        _ = await PdfComposer.ComposeAsync(letterhead, CompositionKit.Compose(letterhead, PageHeight, PdfParagraph.Of("Acme Letterhead")), null, CancellationToken.None);
        using var source = PdfDocumentReader.Open(letterhead.ToArray(), null);

        var creator = CompositionKit.CreateCreator(false);
        var page = creator.ImportPageAsForm(source, 0);
        var section = new PdfSection([PdfParagraph.Of("Dear reader")]) { Setup = CompositionKit.CreateSetup(PageHeight), Stationery = PdfStationery.Behind(page) };
        var (pdf, _) = await CompositionKit.WriteAsync(creator, new(CompositionKit.CreateStyles(creator), [section]), null);
        var text = await Creation.CreatedFiles.TextOfAsync(pdf, 0);

        await Assert.That(text).Contains("Acme Letterhead");
        await Assert.That(text).Contains("Dear reader");
    }
}
