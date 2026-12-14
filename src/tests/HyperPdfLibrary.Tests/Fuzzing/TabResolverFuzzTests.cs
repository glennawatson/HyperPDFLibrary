// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how tab alignment measures the text before the next break.</summary>
public sealed class TabResolverFuzzTests
{
    /// <summary>A decimal tab prefers the last full stop to any comma. Breaks and later tabs both stop measurement.</summary>
    [Test]
    public void AlignmentMeasuresOnlyTheRelevantPartOfTheWord()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        Gen.Select(Gen.Enum<PdfTabAlignment>(), Gen.Enum<PdfTabLeader>(), Gen.OneOf("12,345.67", "12,34", "1234"), Gen.Byte, Gen.Bool).Sample((alignment, leader, text, stop, lineBreak) =>
        {
            const float FontSize = 10;
            const float Half = 0.5F;
            var distance = stop + 1F;
            var word = new Atom(AtomKind.Word, text, ResolvedCharacter.Empty) { Font = font, Size = FontSize, Width = font.Measure(text, FontSize) };
            var tab = new Atom(AtomKind.Tab, string.Empty, ResolvedCharacter.Empty);
            var terminator = lineBreak ? new Atom(AtomKind.Break, string.Empty, ResolvedCharacter.Empty) : tab;
            var gap = TabResolver.Resolve([tab, word, terminator, word], 0, [PdfTabStop.At(0), new(distance, alignment, leader)], 0);
            var point = text.Contains('.', StringComparison.Ordinal) ? text.LastIndexOf('.') : text.LastIndexOf(',');
            var measured = alignment switch
            {
                PdfTabAlignment.Center => word.Width * Half,
                PdfTabAlignment.Decimal when point >= 0 => font.Measure(text.AsSpan(0, point), FontSize),
                PdfTabAlignment.Decimal or PdfTabAlignment.Right => word.Width,
                _ => 0F,
            };
            return gap == new TabGap(0, MathF.Max(0, distance - measured), leader);
        });
    }

    /// <summary>A position very close to a default stop skips that stop instead of producing an invisible tab.</summary>
    [Test]
    public void DefaultStopsLeaveRoomToMove() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (interval, near) =>
        {
            const float Interval = 36;
            const float JustBefore = 0.25F;
            var position = ((interval + 1) * Interval) - (near ? JustBefore : 1);
            var expected = near ? Interval + JustBefore : 1F;
            return TabResolver.Resolve([], 0, [], position) == new TabGap(0, expected, PdfTabLeader.None);
        });
}
