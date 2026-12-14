// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lenient font descriptor metrics and the diagnostics for malformed entries.</summary>
public sealed class FontDescriptorFuzzTests
{
    /// <summary>The reader preserves valid weights, recovers positive descents, and reports nonnumeric entries or incomplete boxes.</summary>
    /// <param name="cancellationToken">Cancels reading the document.</param>
    [Test]
    public void InvalidMetricsReportTheirDescriptor(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var store = FixTestHelpers.Store();
        var reports = new List<PdfDiagnostic>();
        store.Context = new(reports.Add, null, cancellationToken);
        var dict = new PdfDictionary(store);
        var descent = seed + 0x0B;
        dict.Add(KnownName.Descent, PdfValue.FromInteger(descent));
        dict.Add(KnownName.ItalicAngle, PdfValue.FromInteger(-1));
        dict.Add(KnownName.FontWeight, PdfValue.FromInteger(seed));
        dict.Add(KnownName.FontBBox, FixTestHelpers.Numbers(0, 0, 1, 1));
        var valid = FontDescriptor.Read(dict);
        if (reports.Count != 0 || !FuzzInputs.Near(valid.Descent, -descent) || valid.Weight != seed || (valid.Flags & FontFlags.Italic) == 0 || valid.HasFlags)
        {
            return false;
        }

        foreach (var malformed in new[] { PdfValue.FromBoolean(true), FixTestHelpers.Numbers(seed) })
        {
            dict.Set(KnownName.FontBBox, malformed);
            dict.Set(KnownName.Flags, PdfValue.FromBoolean(true));
            var read = FontDescriptor.Read(dict);
            if (!read.HasFlags || read.IsEmbedded || !FuzzInputs.Near(read.Ascent, 0))
            {
                return false;
            }
        }

        return reports.Exists(static report => report.Code == PdfDiagnosticCode.BadFontDescriptor);
    });
}
