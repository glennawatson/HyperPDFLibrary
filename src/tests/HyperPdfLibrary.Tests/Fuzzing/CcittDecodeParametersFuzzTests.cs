// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how bounded fax dimensions are derived from image and filter dictionaries.</summary>
public sealed class CcittDecodeParametersFuzzTests
{
    /// <summary>Missing filter dictionaries use the PDF defaults; positive row counts crop an image and non-positive columns fall back to its width.</summary>
    [Test]
    public void FaxSizeFollowsFilterAndImage() => Gen.Select(Gen.Byte, Gen.SByte, Gen.Bool).Sample(static (width, rows, explicitWidth) =>
    {
        var dict = new PdfDictionary(null);
        if (CcittDecodeParameters.Read(dict) != CcittDecodeParameters.Read(null))
        {
            return false;
        }

        dict.Add(KnownName.Columns, PdfValue.FromInteger(explicitWidth ? width + 1 : -1));
        dict.Add(KnownName.Rows, PdfValue.FromInteger(rows));
        dict.Add(KnownName.BlackIs1, PdfValue.FromBoolean(explicitWidth));
        var size = CcittDecodeParameters.ForImage(dict, new(width + sizeof(ushort), byte.MaxValue));
        return size.Size.Width == (explicitWidth ? width + 1 : width + sizeof(ushort)) && size.Size.Height == (rows > 0 ? rows : byte.MaxValue) && size.BlackIsOne == explicitWidth;
    });
}
