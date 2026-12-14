// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks codec names and positional parameter matching independently of the actual image data.</summary>
public sealed class ImageFiltersFuzzTests
{
    /// <summary>Filter aliases identify the same codec; missing parameters are not taken from the previous filter.</summary>
    [Test]
    public void DecoderAndParametersReferToTheSamePosition() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (prefix, suffix, include) =>
        {
            Filter[] codecs =
            [
                new(KnownName.Crypt, CodecKind.Crypt), new(KnownName.DCT, CodecKind.Jpeg), new(KnownName.DCTDecode, CodecKind.Jpeg),
                new(KnownName.JPXDecode, CodecKind.Jpeg2000), new(KnownName.JBIG2Decode, CodecKind.Jbig2),
                new(KnownName.CCF, CodecKind.Fax), new(KnownName.CCITTFaxDecode, CodecKind.Fax),
            ];
            foreach (var codec in codecs)
            {
                var dictionary = new PdfDictionary(null);
                var filter = PdfValue.FromName(codec.Name);
                var names = new List<PdfValue>();
                var parameters = new List<PdfValue>();
                var expected = new PdfDictionary(null);
                if (prefix)
                {
                    names.Add(PdfValue.FromName(KnownName.ASCIIHexDecode));
                    parameters.Add(PdfValue.FromDictionary(new(null)));
                }

                names.Add(filter);
                if (include)
                {
                    parameters.Add(PdfValue.FromDictionary(expected));
                }

                if (suffix)
                {
                    names.Add(PdfValue.FromName(KnownName.RunLengthDecode));
                }

                var single = !prefix && !suffix;
                var filters = single ? filter : PdfValue.FromArray(new(null, names.ToArray()));
                dictionary.Set(KnownName.Filter, filters);
                dictionary.Set(KnownName.DecodeParms, single ? parameters.FirstOrDefault() : PdfValue.FromArray(new(null, parameters.ToArray())));
                if (ImageFilters.Codec(dictionary) != codec.Kind || ImageFilters.Count(filters) != names.Count || ImageFilters.At(filters, prefix ? 1 : 0) != codec.Name
                    || !ReferenceEquals(ImageFilters.CodecParameters(dictionary), include ? expected : null))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A stream without an image codec does not use an arbitrary byte filter's parameters as image settings.</summary>
    [Test]
    public void ByteOnlyChainsHaveNoImageParameters() =>
        Gen.OneOf(PdfValue.Null, PdfValue.FromName(KnownName.FlateDecode), PdfValue.FromArray(new(null, []))).Sample(static filters =>
        {
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Filter, filters);
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromArray(new(null, [PdfValue.FromDictionary(new(null))])));
            return ImageFilters.Codec(dictionary) == CodecKind.Bytes && ImageFilters.CodecParameters(dictionary) is null;
        });

    /// <summary>Pairs a PDF filter name with the codec used by an image reader.</summary>
    /// <param name="Name">The spelling in the dictionary.</param>
    /// <param name="Kind">The expected codec.</param>
    private sealed record Filter(KnownName Name, CodecKind Kind);
}
