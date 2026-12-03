// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// What one layout pass found that content earlier in the document shows: the page counts, the pages of named targets, the
/// headings and captions, and the heights of balanced columns. The next pass lays the document out with these values, and the
/// passes stop when two in a row find the same.
/// </summary>
[DebuggerDisplay("LayoutResolution: {PageCount} pages, {Targets.Count} targets")]
internal sealed class LayoutResolution
{
    /// <summary>How far two column heights may be apart and still count as the same, in points.</summary>
    private const float HeightTolerance = 0.5F;

    /// <summary>Gets or sets the number of pages.</summary>
    internal int PageCount { get; set; }

    /// <summary>Gets the number of pages of each section, by the section's place counted from 1, less one.</summary>
    internal List<int> SectionPageCounts { get; } = [];

    /// <summary>Gets the named targets, by name.</summary>
    internal Dictionary<string, TargetInfo> Targets { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Gets the headings and captions, in document order.</summary>
    internal List<ContentsEntry> Entries { get; } = [];

    /// <summary>Gets the height of the content of each balanced column region, by the region's number.</summary>
    internal Dictionary<int, float> Regions { get; } = [];

    /// <summary>Gets the number of pages of a section.</summary>
    /// <param name="section">The section's place, counted from 1.</param>
    /// <returns>The pages, or zero when the pass did not reach the section.</returns>
    internal int GetSectionPageCount(int section) => section >= 1 && section <= SectionPageCounts.Count ? SectionPageCounts[section - 1] : 0;

    /// <summary>Determines whether another pass found the same values as this one.</summary>
    /// <param name="other">The other pass's values.</param>
    /// <returns><see langword="true"/> when a further pass would lay the document out the same way.</returns>
    internal bool SameAs(LayoutResolution other)
    {
        if (PageCount != other.PageCount || !SectionPageCounts.SequenceEqual(other.SectionPageCounts) || Targets.Count != other.Targets.Count)
        {
            return false;
        }

        foreach (var (name, target) in Targets)
        {
            if (!other.Targets.TryGetValue(name, out var match) || match != target)
            {
                return false;
            }
        }

        return Entries.SequenceEqual(other.Entries) && SameRegions(other);
    }

    /// <summary>Determines whether another pass measured the same balanced columns.</summary>
    /// <param name="other">The other pass's values.</param>
    /// <returns><see langword="true"/> when every region is within the tolerance.</returns>
    private bool SameRegions(LayoutResolution other)
    {
        if (Regions.Count != other.Regions.Count)
        {
            return false;
        }

        foreach (var (region, height) in Regions)
        {
            if (!other.Regions.TryGetValue(region, out var match) || MathF.Abs(match - height) > HeightTolerance)
            {
                return false;
            }
        }

        return true;
    }
}
