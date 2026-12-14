// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks case-insensitive XFDF attribute selection and conversion to annotation properties.</summary>
public sealed class XfdfAttributesFuzzTests
{
    /// <summary>The longest known attribute plus one, for unmatched lookup lengths.</summary>
    private const int MaxUnknown = 15;

    /// <summary>A value that is neither a coordinate nor a number.</summary>
    private const string Invalid = "invalid";

    /// <summary>Unrecognised attributes change nothing and a malformed line endpoint preserves both coordinates.</summary>
    [Test]
    public void LineAndRectangleCoordinatesStaySeparate() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (x, y, upper) =>
        {
            var annotation = new PdfInterchangeAnnotation("Line");
            var point = string.Create(CultureInfo.InvariantCulture, $"{x},{y}");
            var rect = string.Create(CultureInfo.InvariantCulture, $"0,0,{x},{y}");
            bool Set(string attribute, string value) => XfdfAttributes.Apply(annotation, upper ? attribute.ToUpperInvariant() : attribute, value);
            for (var n = 0; n <= MaxUnknown; n++)
            {
                if (Set(new('x', n), rect))
                {
                    return false;
                }
            }

            return Set("end", point) && Set("start", "1,1") && Set("end", Invalid) && annotation.Line.Span.SequenceEqual([1, 1, x, y])
                && Set("rect", rect) && annotation.Rect is { } box && Math.Abs(box.Width - x) < float.Epsilon && Math.Abs(box.Height - y) < float.Epsilon
                && Set("rect", "?") && annotation.Rect is null
                && Set("color", "#abcdef") && annotation.Color == 0xabcdef && Set("color", "?") && annotation.Color is null
                && Set("interior-color", "000000") && annotation.InteriorColor == 0 && Set("interior-color", "?") && annotation.InteriorColor is null;
        });

    /// <summary>Text, scalar and array attributes populate their own properties without overwriting each other.</summary>
    [Test]
    public void RecognisedAttributesRetainTheirValues() =>
        Gen.Byte.Sample(static suffix =>
        {
            var annotation = new PdfInterchangeAnnotation("Text");
            var id = $"Author{suffix}";
            string[] strings = ["name", "title", "subject", "icon", "symbol", "state", "statemodel", "inreplyto", "replytype", "head", "tail"];
            foreach (var key in strings)
            {
                if (!XfdfAttributes.Apply(annotation, key, $"{key}{id}"))
                {
                    return false;
                }
            }

            string?[] fields = [annotation.Name, annotation.Title, annotation.Subject, annotation.Icon, annotation.Symbol, annotation.State,
                annotation.StateModel, annotation.InReplyTo, annotation.ReplyType, annotation.Head, annotation.Tail];
            var value = suffix.ToString(CultureInfo.InvariantCulture);
            string[] numbers = ["page", "justification", "intensity", "opacity", "width", "dashes", "coords", "fringe", "callout"];
            return fields.SequenceEqual(strings.Select(key => $"{key}{id}"))
                && Array.TrueForAll(numbers, key => XfdfAttributes.Apply(annotation, key, value))
                && annotation.Page == suffix && annotation.Justification == suffix
                && annotation.Intensity.Equals((float)suffix) && annotation.Opacity.Equals((float)suffix) && annotation.Width.Equals((float)suffix)
                && annotation.Dashes.Span.SequenceEqual([(float)suffix]) && annotation.Coords.Span.SequenceEqual([(float)suffix])
                && annotation.Fringe.Span.SequenceEqual([(float)suffix]) && annotation.Callout.Span.SequenceEqual([(float)suffix])
                && XfdfAttributes.Apply(annotation, "page", Invalid) && annotation.Page == 0 && XfdfAttributes.ParseFloat(Invalid) is null;
        });
}
