// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks nested marks and the effect of unmatched ends on image counts.</summary>
public sealed class ScanStateFuzzTests
{
    /// <summary>An artifact mark does not require a marked content ID.</summary>
    private const string Artifact = "artifact";

    /// <summary>A painted image is untagged exactly when no open level has an ID or declares itself an artifact.</summary>
    [Test]
    public void OnlyOpenRealLevelsCount() =>
        Gen.OneOf(Artifact, "marked", "other", "close", "image").Array[0, FuzzInputs.MaximumTokens].Sample(static operations =>
        {
            List<ScannedMark> opened = [];
            var state = new ScanState(opened);
            var stack = new Stack<bool>();
            var images = 0;
            var marks = 0;
            foreach (var operation in operations)
            {
                switch (operation)
                {
                    case "image":
                    {
                        state.Images = true;
                        state.CountImage();
                        images += stack.Contains(true) ? 0 : 1;
                        break;
                    }

                    case "close":
                    {
                        state.Close();
                        _ = stack.TryPop(out _);
                        break;
                    }

                    default:
                    {
                        var marked = operation == "marked";
                        state.Open(new(KnownName.Span, marked ? 0 : -1, null), operation == Artifact);
                        stack.Push(marked || operation == Artifact);
                        marks++;
                        break;
                    }
                }
            }

            return opened.Count == marks && state.UntaggedImages == images && state.Images == operations.Contains("image", StringComparer.Ordinal);
        });
}
