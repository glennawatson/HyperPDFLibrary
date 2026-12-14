// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the spelling-based accessors on scalar values, mixed arrays and dictionaries without an owner.</summary>
public sealed class PdfDictionaryExtensionsFuzzTests
{
    /// <summary>The fractional part generated for a real-valued object.</summary>
    private const double Fraction = 0.5;

    /// <summary>The indirect number of the stream fixture.</summary>
    private const int StreamNumber = 4;

    /// <summary>Mixed arrays expose only text strings or only names as requested; numeric spelling is invariant.</summary>
    [Test]
    public void ScalarKindsKeepTheirOwnRepresentation() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (number, flag, detached) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = detached ? null : doc.Objects;
            var name = PdfValue.FromName(KnownName.Page);
            var expectedText = number.ToString(CultureInfo.InvariantCulture);
            var literal = PdfValue.FromString(Encoding.UTF8.GetBytes(expectedText));
            var integer = PdfValue.FromInteger(number);
            var real = PdfValue.FromReal(number + Fraction);
            var boolean = PdfValue.FromBoolean(flag);
            var array = new PdfArray(store, [name, literal, integer, real, boolean]);
            var dictionary = new PdfDictionary(store);
            dictionary.Set(KnownName.Kids, PdfValue.FromArray(array));
            PdfArray? absent = null;
            return array.Texts().SequenceEqual([expectedText]) && absent.Texts().Length == 0 && absent.NameText(0) is null
                && array.NameText(0) == (detached ? null : "Page") && dictionary.Has("Kids") != detached
                && literal.ScalarText(store) == expectedText && name.ScalarText(store) == (detached ? null : "Page")
                && integer.ScalarText(store) == number.ToString(CultureInfo.InvariantCulture) && real.ScalarText(store) == (number + Fraction).ToString("R", CultureInfo.InvariantCulture)
                && boolean.ScalarText(store) == (flag ? "true" : "false") && PdfValue.FromArray(array).ScalarText(store) is null;
        });

    /// <summary>A stream above the document's byte limit cannot be decoded; absence and a clean stream are distinct.</summary>
    [Test]
    public void ReadingDamagedStreamsReturnsNoPartialData() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (bounded, number) =>
        {
            const string payload = "data";
            using var doc = PdfDocumentReader.OpenWith(
                StructureDocuments.Build(string.Empty, string.Empty, MiniPdf.Stream(string.Empty, payload)),
                new() { MaxDecompressedBytes = bounded ? 1 : payload.Length + number });
            var stream = StoreReading.GetObject(doc.Objects, new(StreamNumber, 0)).AsStream()!;
            PdfStream? absent = null;
            return stream.DecodeOrEmpty().Length == (bounded ? 0 : payload.Length) && absent.DecodeOrEmpty().Length == 0;
        });
}
