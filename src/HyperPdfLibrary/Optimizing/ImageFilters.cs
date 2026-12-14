// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Optimizing;

/// <summary>Reads a stream's filter chain.</summary>
internal static class ImageFilters
{
    /// <summary>Gets the number of filters in a /Filter value.</summary>
    /// <param name="filters">The /Filter value: a name, an array or null.</param>
    /// <returns>The count.</returns>
    internal static int Count(PdfValue filters) => filters.Kind switch
    {
        PdfKind.Name => 1,
        PdfKind.Array => filters.RequireArray().Count,
        _ => 0,
    };

    /// <summary>Gets one filter of a /Filter value.</summary>
    /// <param name="filters">The /Filter value.</param>
    /// <param name="index">The filter's index.</param>
    /// <returns>The filter, or <see cref="KnownName.None"/> for an unknown one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static KnownName At(PdfValue filters, int index) =>
        (filters.Kind == PdfKind.Array ? filters.RequireArray().GetName(index) : filters.AsName()).ToKnownName();

    /// <summary>Finds the image codec in a filter chain.</summary>
    /// <param name="dictionary">The image dictionary.</param>
    /// <returns>The codec.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static CodecKind Codec(PdfDictionary dictionary) => FindCodec(dictionary.Get(KnownName.Filter), out _);

    /// <summary>Gets the parameters at the image codec's position, without borrowing parameters from another filter.</summary>
    /// <param name="dictionary">The image dictionary.</param>
    /// <returns>The parameters, or <see langword="null"/>.</returns>
    internal static PdfDictionary? CodecParameters(PdfDictionary dictionary)
    {
        var parameters = dictionary.Get(KnownName.DecodeParms);
        if (parameters.AsArray() is not { } array)
        {
            return parameters.AsDictionary();
        }

        _ = FindCodec(dictionary.Get(KnownName.Filter), out var index);
        return array.GetDictionary(index);
    }

    /// <summary>Finds the first filter that stops byte decoding or prevents image recoding.</summary>
    /// <param name="filters">The filter name or array.</param>
    /// <param name="index">Receives the filter position, or minus one for a byte-only chain.</param>
    /// <returns>The codec that receives the decoded bytes.</returns>
    private static CodecKind FindCodec(PdfValue filters, out int index)
    {
        var count = Count(filters);
        for (index = 0; index < count; index++)
        {
            var kind = At(filters, index) switch
            {
                KnownName.Crypt => CodecKind.Crypt,
                KnownName.DCTDecode or KnownName.DCT => CodecKind.Jpeg,
                KnownName.JPXDecode => CodecKind.Jpeg2000,
                KnownName.JBIG2Decode => CodecKind.Jbig2,
                KnownName.CCITTFaxDecode or KnownName.CCF => CodecKind.Fax,
                _ => CodecKind.Bytes,
            };
            if (kind != CodecKind.Bytes)
            {
                return kind;
            }
        }

        index = -1;
        return CodecKind.Bytes;
    }
}
