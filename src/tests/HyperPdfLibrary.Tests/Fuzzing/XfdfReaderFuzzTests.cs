// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the XML length bound, field nesting limit and malformed document errors at the public reader.</summary>
public sealed class XfdfReaderFuzzTests
{
    /// <summary>The bounded stream reader leaves the stream open whether or not the complete document fits.</summary>
    [Test]
    public void BoundsAreInclusive() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, fits, streamInput) =>
        {
            var bytes = Encoding.UTF8.GetBytes($"<xfdf><ids original='ID{value}' modified='next'/></xfdf>");
            var options = new PdfInterchangeOptions(bytes.Length - (fits ? 0 : 1));
            using var stream = new MemoryStream(bytes);
            try
            {
                var result = streamInput ? XfdfReader.Read(stream, options) : XfdfReader.Read(bytes, options);
                return fits && stream.CanRead && result.OriginalId == $"ID{value}" && result.ModifiedId == "next";
            }
            catch (PdfException)
            {
                return !fits && stream.CanRead;
            }
        });

    /// <summary>Only an XFDF root and a well-formed tree are accepted. The last permitted field depth can still hold a value.</summary>
    [Test]
    public void RootAndDepthAreChecked() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (xfdf, complete, tooDeep) =>
        {
            var root = xfdf ? "xfdf" : "unrelated";
            var depth = PdfLimits.MaxNesting + (tooDeep ? 1 : 0);
            var xml = new StringBuilder().Append('<').Append(root).Append("><fields>");
            _ = xml.Insert(xml.Length, "<field name='A'>", depth);
            _ = xml.Append("<value>last</value>").Insert(xml.Length, "</field>", depth);
            if (complete)
            {
                _ = xml.Append("</fields></").Append(root).Append('>');
            }

            try
            {
                var parsed = XfdfReader.Read(Encoding.UTF8.GetBytes(xml.ToString()));
                return xfdf && complete && !tooDeep && parsed.Fields.Single().Value == "last";
            }
            catch (PdfException)
            {
                return !xfdf || !complete || tooDeep;
            }
        });
}
