// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Json;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lossless JSON representations of strings, names and indirect references.</summary>
public sealed class PdfJsonStringsFuzzTests
{
    /// <summary>Both textual and binary encodings preserve every source byte.</summary>
    [Test]
    public void EncodingsPreserveBytes() =>
        FuzzInputs.Bytes.Sample(static bytes =>
            bytes.AsSpan().SequenceEqual(PdfJsonStrings.DecodeName(PdfJsonStrings.EncodeName(bytes)))
            && bytes.AsSpan().SequenceEqual(PdfJsonStrings.DecodeString(PdfJsonStrings.EncodeString(bytes))));

    /// <summary>Text written by the PDF text encoder can be imported with or without the explicit text prefix.</summary>
    [Test]
    public void TextPrefixIsOptional() =>
        Gen.Int.Sample(static value =>
        {
            var text = value.ToString(CultureInfo.InvariantCulture);
            var expected = PdfText.Encode(text);
            var prefixed = $"u:{text}";
            return PdfJsonStrings.EncodeString(expected) == prefixed
                && PdfJsonStrings.DecodeString(text).AsSpan().SequenceEqual(expected)
                && PdfJsonStrings.DecodeString(prefixed).AsSpan().SequenceEqual(expected);
        });

    /// <summary>Only two unsigned decimal numbers followed by R form a reference.</summary>
    [Test]
    public void ReferenceRequiresAllThreeParts() =>
        Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue]).Sample(static (number, generation) =>
        {
            var prefix = string.Create(CultureInfo.InvariantCulture, $"{number} {generation}");
            return PdfJsonStrings.TryParseReference($"{prefix} R", out var id) && id == new PdfObjectId(number, generation)
                && !PdfJsonStrings.TryParseReference(prefix, out _) && !PdfJsonStrings.TryParseReference($"{prefix} r", out _)
                && !PdfJsonStrings.TryParseReference($"-{prefix} R", out _)
                && !PdfJsonStrings.TryParseReference(string.Create(CultureInfo.InvariantCulture, $"{number} -{generation} R"), out _);
        });
}
