// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>Reads the CCITTFaxDecode filter parameters (ISO 32000-2 table 11) into HyperCodecs fax options.</summary>
internal static class CcittDecodeParameters
{
    /// <summary>The width in pixels when /Columns is missing.</summary>
    private const int DefaultColumns = 1728;

    /// <summary>The widest line decoded; wider /Columns values are clamped.</summary>
    private const int MaxColumns = 1 << 20;

    /// <summary>Reads the parameters as written, using the specification defaults for missing entries.</summary>
    /// <param name="parameters">The /DecodeParms dictionary, or <see langword="null"/>.</param>
    /// <returns>The options; the size holds /Columns and /Rows, where zero rows means /Rows is missing.</returns>
    internal static CcittPdfFaxOptions Read(PdfDictionary? parameters) =>
        parameters is null
            ? new(new(DefaultColumns, 0), 0, false, false, true, false)
            : new(
                new(parameters.GetInt32(KnownName.Columns, DefaultColumns), parameters.GetInt32(KnownName.Rows, 0)),
                parameters.GetInt32(KnownName.K, 0),
                parameters.GetBoolean(KnownName.EndOfLine, false),
                parameters.GetBoolean(KnownName.EncodedByteAlign, false),
                parameters.GetBoolean(KnownName.EndOfBlock, true),
                parameters.GetBoolean(KnownName.BlackIs1, false));

    /// <summary>
    /// Reads the parameters for decoding into an image of a known size. A missing or bad /Columns takes the image width, and
    /// a positive /Rows smaller than the image height limits the rows decoded.
    /// </summary>
    /// <param name="parameters">The /DecodeParms dictionary, or <see langword="null"/>.</param>
    /// <param name="size">The image's /Width and /Height, both positive.</param>
    /// <returns>The options, whose size is the coded columns and the rows to decode.</returns>
    internal static CcittPdfFaxOptions ForImage(PdfDictionary? parameters, ImageSize size)
    {
        var options = Read(parameters);
        var columns = Math.Clamp(options.Size.Width > 0 ? options.Size.Width : size.Width, 1, MaxColumns);
        var rows = options.Size.Height > 0 ? Math.Min(options.Size.Height, size.Height) : size.Height;
        return options with { Size = new(columns, rows) };
    }
}
