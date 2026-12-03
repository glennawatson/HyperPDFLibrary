// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks reading SVG lengths, colours, transforms and number lists.</summary>
public sealed class SvgValuesTests
{
    /// <summary>The length 100% is in the length tests.</summary>
    private const float Reference = 200F;

    /// <summary>The font size 1em is in the length tests.</summary>
    private const float FontSize = 10F;

    /// <summary>How far a read value may be from the expected one.</summary>
    private const float Tolerance = 0.001F;

    /// <summary>Lengths are read in every unit the reader knows.</summary>
    /// <param name="text">The length.</param>
    /// <param name="expected">The length in user units.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("12", 12F)]
    [Arguments("12px", 12F)]
    [Arguments("50%", 100F)]
    [Arguments("3pt", 4F)]
    [Arguments("1pc", 16F)]
    [Arguments("25.4mm", 96F)]
    [Arguments("2.54cm", 96F)]
    [Arguments("1in", 96F)]
    [Arguments("2em", 20F)]
    public async Task LengthsAreRead(string text, float expected)
    {
        var read = SvgValues.TryReadLength(text, Reference, FontSize, out var value);

        await Assert.That(read).IsTrue();
        await Assert.That(value).IsEqualTo(expected).Within(Tolerance);
    }

    /// <summary>Text that is not a length, or in a unit the reader does not know, is refused.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(null)]
    [Arguments(" ")]
    [Arguments("abc")]
    [Arguments("1e99999")]
    [Arguments("3ft")]
    [Arguments("3x")]
    [Arguments("3pz")]
    [Arguments("3mz")]
    [Arguments("3cz")]
    [Arguments("3iz")]
    [Arguments("3ez")]
    [Arguments("3zx")]
    [Arguments("3zt")]
    [Arguments("3zc")]
    [Arguments("3zm")]
    [Arguments("3zn")]
    [Arguments("3pxx")]
    [Arguments("3p")]
    [Arguments("3m")]
    [Arguments("3e")]
    [Arguments("3xp")]
    [Arguments("3xe")]
    [Arguments("3xi")]
    [Arguments("3xx")]
    [Arguments("3%x")]
    [Arguments("3x%")]
    [Arguments("3mx")]
    [Arguments("3cx")]
    [Arguments("3ix")]
    [Arguments("3ex")]
    [Arguments("3em%")]
    public async Task OtherLengthsAreRefused(string? text) =>
        await Assert.That(SvgValues.TryReadLength(text, Reference, FontSize, out _)).IsFalse();

    /// <summary>Colours are read from short and long hex, rgb() with numbers or percentages, and names.</summary>
    /// <param name="text">The colour.</param>
    /// <param name="red">The red expected.</param>
    /// <param name="green">The green expected.</param>
    /// <param name="blue">The blue expected.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("#f00", 1F, 0F, 0F)]
    [Arguments("#00ff00", 0F, 1F, 0F)]
    [Arguments("rgb(0, 0, 255)", 0F, 0F, 1F)]
    [Arguments("RGB(100%, 50%, 0%)", 1F, 0.5F, 0F)]
    [Arguments("white", 1F, 1F, 1F)]
    public async Task ColoursAreRead(string text, float red, float green, float blue)
    {
        var read = SvgValues.TryReadColor(text, out var color);

        await Assert.That(read).IsTrue();
        await Assert.That(Vector3.Distance(color, new(red, green, blue))).IsLessThan(Tolerance);
    }

    /// <summary>Text that is not a colour the reader knows is refused.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("#ff")]
    [Arguments("#ggg")]
    [Arguments("rgb(1, 2)")]
    [Arguments("rgb(a, 2, 3)")]
    [Arguments("notacolour")]
    public async Task OtherColoursAreRefused(string text) =>
        await Assert.That(SvgValues.TryReadColor(text, out _)).IsFalse();

    /// <summary>Every kind of transform is read, and a list is applied in order.</summary>
    /// <param name="text">The transform list.</param>
    /// <param name="x">The x a point at (1, 0) is expected to move to.</param>
    /// <param name="y">The y a point at (1, 0) is expected to move to.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("", 1F, 0F)]
    [Arguments("matrix(1 0 0 1 5 6)", 6F, 6F)]
    [Arguments("translate(5)", 6F, 0F)]
    [Arguments("translate(5, 6)", 6F, 6F)]
    [Arguments("scale(2)", 2F, 0F)]
    [Arguments("scale(2 3)", 2F, 0F)]
    [Arguments("rotate(90)", 0F, 1F)]
    [Arguments("rotate(180 1 0)", 1F, 0F)]
    [Arguments("skewX(45)", 1F, 0F)]
    [Arguments("skewY(45)", 1F, 1F)]
    [Arguments("translate(1,0), scale(2)", 3F, 0F)]
    public async Task TransformsAreRead(string text, float x, float y)
    {
        var read = SvgValues.TryReadTransform(text, out var transform);
        var moved = Vector2.Transform(Vector2.UnitX, transform);

        await Assert.That(read).IsTrue();
        await Assert.That(Vector2.Distance(moved, new(x, y))).IsLessThan(Tolerance);
    }

    /// <summary>A transform list with a part that cannot be read is refused.</summary>
    /// <param name="text">The transform list.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("translate")]
    [Arguments("(5)")]
    [Arguments("scale)1(")]
    [Arguments("spin(5)")]
    [Arguments("matrix(1 2)")]
    [Arguments("rotate()")]
    public async Task OtherTransformsAreRefused(string text) =>
        await Assert.That(SvgValues.TryReadTransform(text, out _)).IsFalse();

    /// <summary>Number lists are read up to the first thing that is not a number.</summary>
    /// <param name="text">The list.</param>
    /// <param name="expected">The numbers expected.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(null, new float[0])]
    [Arguments("1,2 -3.5e1 +4E-1", new[] { 1F, 2F, -35F, 0.4F })]
    [Arguments("1e 2", new[] { 1F })]
    [Arguments("1e+ 2", new[] { 1F })]
    [Arguments("5 x 6", new[] { 5F })]
    [Arguments("1e40", new float[0])]
    public async Task NumberListsAreRead(string? text, float[] expected) =>
        await Assert.That(SvgValues.ReadNumberList(text).ToArray()).IsEquivalentTo(expected);
}
