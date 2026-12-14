// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Robustness;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the first-page identity, required integers and byte ranges in the linearization dictionary.</summary>
public sealed class PdfDocumentLinearizationFuzzTests
{
    /// <summary>The dictionary has to name the actual first page.</summary>
    private const int PageNumber = 3;

    /// <summary>The first indirect object in the two-page reference layout.</summary>
    private const int LinearizationObject = 7;

    /// <summary>Every required header field is checked even when all the other fields are valid.</summary>
    [Test]
    public void RequiredFieldsDescribeThisFile() =>
        Gen.Select(Gen.Bool, Gen.Int[0, PageNumber], Gen.Byte).Sample(static (present, first, value) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            var header = new PdfDictionary(store);
            var length = PdfValue.FromInteger(store.Source.Length);
            header.Set(store.Names.Intern("Linearized"), PdfValue.FromReal(1));
            header.Set(KnownName.L, length);
            header.Set(KnownName.N, PdfValue.FromInteger(1));
            header.Set(KnownName.O, PdfValue.FromInteger(PageNumber));
            header.Set(KnownName.E, PdfValue.FromInteger(1));
            header.Set(KnownName.T, PdfValue.FromInteger(1));
            if (present)
            {
                header.Set(KnownName.P, PdfValue.FromInteger(0));
            }

            if (PdfDocumentLinearization.ReadParameters(doc, header) is not { FirstPageIndex: 0, Hints.Length: 0 })
            {
                return false;
            }

            var invalid = PdfValue.FromInteger(-1 - value);
            foreach (var key in new[] { KnownName.L, KnownName.N, KnownName.O, KnownName.E, KnownName.T, KnownName.P })
            {
                if (!Reject(key, invalid) || !Reject(key, PdfValue.FromReal(1)))
                {
                    return false;
                }
            }

            return Reject(store.Names.Intern("Linearized"), invalid) && Reject(KnownName.L, PdfValue.FromInteger(store.Source.Length + 1))
                && Reject(KnownName.N, PdfValue.FromInteger(PageNumber)) && Reject(KnownName.O, PdfValue.FromInteger(PageNumber + 1))
                && Reject(KnownName.P, PdfValue.FromInteger(first + 1)) && Reject(KnownName.T, length);

            bool Reject(PdfName key, PdfValue replacement)
            {
                var changed = header.Clone();
                changed.Set(key, replacement);
                return PdfDocumentLinearization.ReadParameters(doc, changed) is null;
            }
        });

    /// <summary>One or two ranges must fit entirely inside the file. Either endpoint can be the invalid operand.</summary>
    [Test]
    public void HintOffsetsAndLengthsStayInsideTheFile() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (secondary, checkLength, shrink) =>
        {
            using var doc = PdfDocumentReader.Open(LinearizedDocuments.CreateWithSecondHint(), null);
            var store = doc.Objects;
            var header = StoreReading.GetDictionary(store, new(LinearizationObject, 0))!.Clone();
            var one = PdfValue.FromInteger(1);
            var length = store.Source.Length;
            bool Accept(PdfValue number)
            {
                var list = new PdfArray(store);
                if (secondary)
                {
                    list.Add(one);
                    list.Add(one);
                }

                list.Add(checkLength ? one : number);
                list.Add(checkLength ? number : one);
                header.Set(KnownName.H, PdfValue.FromArray(list));
                return PdfDocumentLinearization.ReadParameters(doc, header) is not null;
            }

            header.Set(KnownName.H, one);
            var correct = PdfDocumentLinearization.ReadParameters(doc, header) is null
                && Accept(PdfValue.FromInteger(length - 1 - shrink)) && !Accept(PdfValue.FromReal(1))
                && !Accept(PdfValue.FromInteger(0)) && !Accept(PdfValue.FromInteger(length));
            header.Set(KnownName.H, PdfValue.FromArray(new(store, [one])));
            return correct && PdfDocumentLinearization.ReadParameters(doc, header) is null;
        });
}
