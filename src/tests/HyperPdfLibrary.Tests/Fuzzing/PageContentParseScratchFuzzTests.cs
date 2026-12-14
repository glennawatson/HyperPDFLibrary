// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the lifetime of the buffers reused between page reads.</summary>
public sealed class PageContentParseScratchFuzzTests
{
    /// <summary>The largest list the parser retains between documents.</summary>
    private const int Retained = 1 << 16;

    /// <summary>How many different sizes above the retention limit to sample.</summary>
    private const int Samples = 4;

    /// <summary>Normal lists are reused, while unusually large buffers do not stay rooted by the document.</summary>
    [Test]
    public void LargeBuffersAreReturnedAfterARead() =>
        Gen.Byte.Sample(
            static extra =>
            {
                var state = new PageContentParseScratch();
                var objects = state.Objects;
                var segments = state.Segments;
                var glyphs = state.Glyphs;
                state.Clear();
                if (!ReferenceEquals(objects, state.Objects) || !ReferenceEquals(segments, state.Segments) || !ReferenceEquals(glyphs, state.Glyphs))
                {
                    return false;
                }

                var capacity = Retained + 1 + extra;
                _ = objects.EnsureCapacity(capacity);
                _ = segments.EnsureCapacity(capacity);
                _ = glyphs.EnsureCapacity(capacity);
                state.Clear();
                return state.Objects.Capacity < capacity && state.Segments.Capacity < capacity && state.Glyphs.Capacity < capacity;
            },
            iter: Samples);
}
