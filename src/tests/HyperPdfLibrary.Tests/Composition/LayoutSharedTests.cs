// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks what layout passes share: the parts of named blocks, and whether two passes found the same values.</summary>
public sealed class LayoutSharedTests
{
    /// <summary>The left edge of a part.</summary>
    private const float Left = 10F;

    /// <summary>The width of a part.</summary>
    private const float Width = 50F;

    /// <summary>The height of a part.</summary>
    private const float Height = 20F;

    /// <summary>The height of a balanced column region.</summary>
    private const float RegionHeight = 100F;

    /// <summary>The page the parts after the first page are on.</summary>
    private const int SecondPage = 2;

    /// <summary>The number of parts kept apart in the joining test.</summary>
    private const int SeparateParts = 3;

    /// <summary>Parts of a block on the same page and column are joined, and parts on another page or column are kept apart.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PartsOnTheSameColumnAreJoined()
    {
        var shared = new LayoutShared(new() { CaptureLayout = true }, null);

        shared.AddFragment("a", 1, new(Left, Height, Width, Height));
        shared.AddFragment("a", 1, new(Left, 0F, Width + Left, Height));
        shared.AddFragment("a", 1, new(Width + Left, 0F, Width, Height));
        shared.AddFragment("a", SecondPage, new(Left, 0F, Width, Height));
        var fragments = shared.GetBlocks().Single().Fragments;

        await Assert.That(fragments.Count).IsEqualTo(SeparateParts);
        await Assert.That(fragments[0].Bounds).IsEqualTo(new(Left, 0F, Width + Left, Height + Height));
        await Assert.That(shared.GetBlocks().Single().LastPage).IsEqualTo(SecondPage);
    }

    /// <summary>Parts are not kept unless the layout is captured.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PartsAreKeptOnlyWhenCaptured()
    {
        var shared = new LayoutShared(new(), null);

        shared.AddFragment("a", 1, new(Left, 0F, Width, Height));

        await Assert.That(shared.GetBlocks()).IsEmpty();
    }

    /// <summary>A block with no parts has no first or last page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BlocksWithoutPartsHaveNoPages()
    {
        var block = new PdfLayoutBlock("a", []);

        await Assert.That(block.FirstPage).IsEqualTo(0);
        await Assert.That(block.LastPage).IsEqualTo(0);
    }

    /// <summary>A section's page count is zero for a section the pass did not reach.</summary>
    /// <param name="section">The section's place, counted from 1.</param>
    /// <param name="expected">The page count.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(1, SecondPage)]
    [Arguments(SecondPage, 0)]
    public async Task SectionPageCountsAreZeroOutsideThePass(int section, int expected)
    {
        var resolution = new LayoutResolution();
        resolution.SectionPageCounts.Add(SecondPage);

        await Assert.That(resolution.GetSectionPageCount(section)).IsEqualTo(expected);
    }

    /// <summary>Two passes are the same only when every value matches, with column heights within a small tolerance.</summary>
    /// <param name="change">What the second pass changes.</param>
    /// <param name="expected">Whether the passes are the same.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("none", true)]
    [Arguments("pages", false)]
    [Arguments("sections", false)]
    [Arguments("target count", false)]
    [Arguments("target name", false)]
    [Arguments("target page", false)]
    [Arguments("entries", false)]
    [Arguments("region count", false)]
    [Arguments("region number", false)]
    [Arguments("region height", false)]
    [Arguments("region nudge", true)]
    public async Task PassesAreComparedByEveryValue(string change, bool expected)
    {
        var first = Resolution();
        var second = Resolution();
        Change(second, change);

        await Assert.That(first.SameAs(second)).IsEqualTo(expected);
    }

    /// <summary>Makes a pass's values with one of each kind.</summary>
    /// <returns>The values.</returns>
    private static LayoutResolution Resolution()
    {
        var resolution = new LayoutResolution { PageCount = 1 };
        resolution.SectionPageCounts.Add(1);
        resolution.Targets.Add("t", new("t", 1, "1"));
        resolution.Entries.Add(new(null, 1, "Heading", "t", 1, "1"));
        resolution.Regions.Add(1, RegionHeight);
        return resolution;
    }

    /// <summary>Changes one value of a pass.</summary>
    /// <param name="resolution">The values.</param>
    /// <param name="change">What to change.</param>
    private static void Change(LayoutResolution resolution, string change)
    {
        switch (change)
        {
            case "pages":
            {
                resolution.PageCount++;
                break;
            }

            case "sections":
            {
                resolution.SectionPageCounts[0]++;
                break;
            }

            case "target count":
            {
                resolution.Targets.Add("u", new("u", 1, "1"));
                break;
            }

            case "target name":
            {
                _ = resolution.Targets.Remove("t");
                resolution.Targets.Add("u", new("u", 1, "1"));
                break;
            }

            case "target page":
            {
                resolution.Targets["t"] = new("t", SecondPage, "2");
                break;
            }

            case "entries":
            {
                resolution.Entries.Clear();
                break;
            }

            case "region count":
            {
                resolution.Regions.Add(SecondPage, RegionHeight);
                break;
            }

            case "region number":
            {
                _ = resolution.Regions.Remove(1);
                resolution.Regions.Add(SecondPage, RegionHeight);
                break;
            }

            case "region height":
            {
                resolution.Regions[1] = RegionHeight + Height;
                break;
            }

            case "region nudge":
            {
                resolution.Regions[1] = RegionHeight + (Height / RegionHeight);
                break;
            }
        }
    }
}
