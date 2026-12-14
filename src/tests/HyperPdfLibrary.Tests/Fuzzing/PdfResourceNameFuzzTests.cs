// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the text, UTF-8 spelling and equality of page resource names, including their default value.</summary>
public sealed class PdfResourceNameFuzzTests
{
    /// <summary>Name equality is ordinal and a default name compares equal only to another default name.</summary>
    [Test]
    public void ResourceNamesUseOrdinalText() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, unset, equal) =>
        {
            var spelling = $"R{Encoding.UTF8.GetString(bytes)}";
            var left = unset ? default : new PdfResourceName(spelling);
            var right = equal ? left : new PdfResourceName($"{spelling}x");
            return left.Value == (unset ? null : spelling) && left.ToString() == (unset ? string.Empty : spelling)
                && left.Utf8.SequenceEqual(Encoding.UTF8.GetBytes(left.ToString())) && left.GetHashCode() == (unset ? 0 : spelling.GetHashCode(StringComparison.Ordinal))
                && left.Equals(right) == equal && left.Equals((object)right) == equal && !left.Equals((object)spelling) && (left == right) == equal && (left != right) != equal;
        });
}
