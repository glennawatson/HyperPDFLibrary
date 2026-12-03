// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks how printed form controls are drawn and tagged, and the plain text of inline content.</summary>
public sealed class FormFieldDrawingTests
{
    /// <summary>The side of the test box.</summary>
    private const float Side = 20F;

    /// <summary>A size the field asks for its text.</summary>
    private const float FixedSize = 7F;

    /// <summary>The commands of a control with a check mark: its outline and the mark.</summary>
    private const int WithMark = 2;

    /// <summary>Each kind of control draws its outline, a checked mark or its value, and is tagged with its role and state.</summary>
    /// <param name="type">The control's type.</param>
    /// <param name="value">Its value.</param>
    /// <param name="isChecked">Whether it is checked.</param>
    /// <param name="fontSize">The size it asks for its text, or <see langword="null"/>.</param>
    /// <param name="tagged">Whether the paragraph has a structure node.</param>
    /// <param name="commands">The number of commands expected.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfFieldType.CheckBox, null, true, null, true, WithMark)]
    [Arguments(PdfFieldType.CheckBox, null, false, null, true, 1)]
    [Arguments(PdfFieldType.RadioButton, null, true, null, false, WithMark)]
    [Arguments(PdfFieldType.RadioButton, null, false, null, true, 1)]
    [Arguments(PdfFieldType.PushButton, "Go", false, FixedSize, true, WithMark)]
    [Arguments(PdfFieldType.Text, "Ann", false, null, true, WithMark)]
    [Arguments(PdfFieldType.Text, "", false, null, false, 1)]
    public async Task ControlsAreDrawnAndTagged(PdfFieldType type, string? value, bool isChecked, float? fontSize, bool tagged, int commands)
    {
        var field = new PdfFormField(type, "field") { Value = value, IsChecked = isChecked, FontSize = fontSize, Tooltip = tagged && type != PdfFieldType.Text ? "Tip" : null };
        var parent = tagged ? new StructNode("P", null, PdfTagOptions.Default) : null;

        var drawn = FormFieldDrawing.Print(field, new(0F, 0F, Side, Side), Format(), parent, PdfArtifactKind.Layout);

        await Assert.That(drawn.Count).IsEqualTo(commands);
        await Assert.That(drawn[0].Node is not null).IsEqualTo(tagged);
    }

    /// <summary>A control whose text has no typeface is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ValuesNeedATypeface()
    {
        var format = Format() with { Family = null };

        await Assert.That(() => FormFieldDrawing.Print(new(PdfFieldType.Text, "field") { Value = "x" }, new(0F, 0F, Side, Side), format, null, PdfArtifactKind.Layout))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Plain text keeps runs, link text, a space for tabs and breaks, images' text and formulas, and leaves out the rest.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InlineTextIsPlain()
    {
        var creator = CompositionKit.CreateCreator(false);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, 1, 1, new byte[1]), PdfImageOptions.Default, CancellationToken.None);
        PdfInline deep = new PdfRun("hidden");
        for (var i = 0; i <= PdfLimits.MaxNesting; i++)
        {
            deep = new PdfHyperlink(PdfLinkTarget.ToPage(1), [deep]);
        }

        PdfInline[] inlines =
        [
            new PdfRun("a"),
            PdfHyperlink.To(PdfLinkTarget.ToPage(1), "b"),
            PdfTab.Instance,
            PdfLineBreak.Instance,
            new PdfInlineImage(image, Side, Side) { ActualText = "c" },
            new PdfInlineImage(image, Side, Side),
            new PdfMath(PdfMathText.Identifier("x")),
            PdfFootnote.Of("note"),
            deep,
        ];

        await Assert.That(InlineText.Of(inlines)).IsEqualTo("ab  cx");
    }

    /// <summary>Gets the Normal style's character formatting.</summary>
    /// <returns>The formatting.</returns>
    private static ResolvedCharacter Format()
    {
        var creator = CompositionKit.CreateCreator(false);
        return CompositionKit.CreateStyles(creator).Resolve(PdfStyleNames.Normal).Character;
    }
}
