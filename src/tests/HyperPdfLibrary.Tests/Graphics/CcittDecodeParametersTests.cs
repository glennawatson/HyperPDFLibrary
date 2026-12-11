// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>Tests how the CCITTFaxDecode parameters of ISO 32000-2 table 11 are read into HyperCodecs fax options.</summary>
public sealed class CcittDecodeParametersTests
{
    /// <summary>The /Columns default.</summary>
    private const int DefaultColumns = 1728;

    /// <summary>The image width.</summary>
    private const int Width = 40;

    /// <summary>The image height.</summary>
    private const int Height = 30;

    /// <summary>The widest line the reader decodes.</summary>
    private const int MaxColumns = 1 << 20;

    /// <summary>Verifies that missing parameters take the defaults the standard gives.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingParametersTakeTheDefaults()
    {
        var options = CcittDecodeParameters.Read(null);

        await Assert.That(options).IsEqualTo(new(new(DefaultColumns, 0), 0, false, false, true, false));
        await Assert.That(CcittDecodeParameters.Read(new(null))).IsEqualTo(options);
    }

    /// <summary>Verifies that every entry is read into the matching option.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EveryEntryIsRead()
    {
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.K, PdfValue.FromInteger(-1));
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(Width));
        parameters.Add(KnownName.Rows, PdfValue.FromInteger(Height));
        parameters.Add(KnownName.EndOfLine, PdfValue.FromBoolean(true));
        parameters.Add(KnownName.EncodedByteAlign, PdfValue.FromBoolean(true));
        parameters.Add(KnownName.EndOfBlock, PdfValue.FromBoolean(false));
        parameters.Add(KnownName.BlackIs1, PdfValue.FromBoolean(true));

        var options = CcittDecodeParameters.Read(parameters);

        await Assert.That(options).IsEqualTo(new(new(Width, Height), -1, true, true, false, true));
    }

    /// <summary>Verifies that a /Columns of zero or less takes the image width.</summary>
    /// <param name="columns">The /Columns value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-5)]
    public async Task BadColumnsTakeTheImageWidth(int columns)
    {
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(columns));

        var options = CcittDecodeParameters.ForImage(parameters, new(Width, Height));

        await Assert.That(options.Size.Width).IsEqualTo(Width);
    }

    /// <summary>Verifies that a huge /Columns is clamped so a small file cannot claim a vast line.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HugeColumnsAreClamped()
    {
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(int.MaxValue));

        var options = CcittDecodeParameters.ForImage(parameters, new(Width, Height));

        await Assert.That(options.Size.Width).IsEqualTo(MaxColumns);
    }

    /// <summary>Verifies that /Rows limits the rows decoded only when it is positive and below the image height.</summary>
    /// <param name="rows">The /Rows value, or 0 to leave it out.</param>
    /// <param name="expected">The rows decoded.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Height)]
    [Arguments(10, 10)]
    [Arguments(Height * 2, Height)]
    public async Task RowsLimitTheDecodeWithinTheImage(int rows, int expected)
    {
        var parameters = new PdfDictionary(null);
        if (rows != 0)
        {
            parameters.Add(KnownName.Rows, PdfValue.FromInteger(rows));
        }

        var options = CcittDecodeParameters.ForImage(parameters, new(Width, Height));

        await Assert.That(options.Size.Height).IsEqualTo(expected);
    }
}
