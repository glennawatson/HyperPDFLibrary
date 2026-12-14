// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks leased page building state and the character indexes produced by streaming search.</summary>
public sealed class TextPageBuildFuzzTests
{
    /// <summary>Character slots beyond the shared pool's retention limit.</summary>
    private const int OversizeCapacity = (1 << 16) + 1;

    /// <summary>Returning after disposal cannot keep state on the document or pool an oversized list.</summary>
    [Test]
    public void LeasesReturnToTheirOwnerOnce() => Gen.Bool.Sample(static oversized =>
    {
        var document = ManagedTestRegistration.Open(TextTestDocument.Create(string.Empty).ToBytes(), null);
        TextPageBuildState reused;
        using (document)
        {
            var first = TextPageBuild.Rent(document);
            var second = TextPageBuild.Rent(document);
            TextPageBuild.Return(document, first);
            TextPageBuild.Return(document, second);
            reused = TextPageBuild.Rent(document);
            var spare = TextPageBuild.Rent(document);
            if (ReferenceEquals(first, second) || !ReferenceEquals(first, reused) || !ReferenceEquals(second, spare))
            {
                return false;
            }

            if (oversized)
            {
                reused.Chars.Capacity = OversizeCapacity;
            }
        }

        TextPageBuild.Return(document, reused);
        TextPageBuild.Release(document);
        return document.State.TextBuild is null && ReferenceEquals(document.DrawingServices.TextBuildStates.Take(), oversized ? null : reused);
    });

    /// <summary>Searching directly from build characters skips unmapped slots but reports matches in original character coordinates.</summary>
    [Test]
    public void SearchUsesCharacterPositions() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, blank) =>
    {
        var state = new TextPageBuildState();
        var prefix = offset;
        var unprinted = default(TextBuildChar) with { Kind = PdfTextCharKind.NotUnicode, Unicode = 'X', Run = -1 };
        var character = unprinted with { Kind = PdfTextCharKind.ActualText, Unicode = 'a', InText = true };
        var page = new PdfPage(0, default, new(null), default);
        var found = new List<PdfTextMatch>();
        var query = blank ? string.Empty : "a";
        for (var i = 0; i < prefix; i++)
        {
            state.Chars.Add(unprinted);
        }

        state.Chars.Add(character);
        TextPageBuild.Find(state, false, query, default, found, static (list, start, count) => list.Add(new(start, count)));
        TextPageBuild.Find(state, false, "a", default, found, static (list, start, count) => list.Add(new(start, count)));
        state.Chars.Add(unprinted);
        state.Chars.Add(character with { Run = 1 });
        var built = TextPageBuild.Build(state, page, false);
        return state.Chars.Count == 0 && built.Text == "a" && built.CharIndexFromTextIndex(0) == 1
            && (blank ? found.Count == 0 : found.SequenceEqual([new PdfTextMatch(prefix, 1)]));
    });
}
