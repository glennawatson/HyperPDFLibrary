// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the ASCII bytes used for link targets, including existing percent escapes and non-ASCII paths.</summary>
public sealed class LinkAnnotationsFuzzTests
{
    /// <summary>ASCII syntax stays literal while every UTF-8 octet of a non-ASCII character becomes one percent escape.</summary>
    [Test]
    public void LinkTargetsEscapeUtf8Bytes() =>
        Gen.Select(Gen.String, Gen.Byte).Sample(static (suffix, page) =>
        {
            const byte FirstNonAscii = 0x80;
            var path = $"https://example.test/a%2Fb/猫🐈/{suffix}";
            var expected = new StringBuilder();
            foreach (var value in Encoding.UTF8.GetBytes(path))
            {
                if (value < FirstNonAscii)
                {
                    _ = expected.Append((char)value);
                }
                else
                {
                    _ = expected.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
                }
            }

            return Encoding.ASCII.GetString(LinkAnnotations.ToAscii(path)) == expected.ToString() && LinkAnnotations.GetPageName(page) == string.Create(CultureInfo.InvariantCulture, $"__page{page}");
        });
}
