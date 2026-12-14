// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the DSC page ordinals, bounding box and EPS rules of a generated print job.</summary>
public sealed class PostScriptPagesFuzzTests
{
    /// <summary>The number of print jobs to write.</summary>
    private const int Samples = 12;

    /// <summary>A document emits one sequential ordinal and showpage per output page; EPS emits no showpage.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task PageOrdinalsCountOutputPages(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(
            async (size, eps, printing) =>
            {
                var side = size + 1;
                var creator = new PdfDocumentCreator(new());
                using (var page = creator.BeginPage(side, side))
                {
                    page.FillRectangle(1, 0, 0, 0, 0, side, side);
                    _ = page.Finish();
                }

                using var document = ManagedTestRegistration.Open(creator.ToArray(), null);
                using var renderer = new PdfPageRenderer(document);
                await using var output = new MemoryStream();
                var flags = printing ? PdfRenderFlags.Annotations | PdfRenderFlags.Printing : PdfRenderFlags.None;
                var report = await renderer.WritePostScriptAsync(eps ? [0] : [0, 0], flags, eps ? PdfPostScriptOptions.Eps : PdfPostScriptOptions.Document, output, cancellationToken);
                var lines = Encoding.ASCII.GetString(output.ToArray()).Split('\n');
                var expected = eps ? new[] { "%%Page: 1 1" } : ["%%Page: 1 1", "%%Page: 2 2"];
                await Assert.That(lines.Where(static line => line.StartsWith("%%Page:", StringComparison.Ordinal)).SequenceEqual(expected)).IsTrue();
                await Assert.That(lines).Contains(string.Create(CultureInfo.InvariantCulture, $"%%BoundingBox: 0 0 {side} {side}"));
                await Assert.That(report.PagesWritten).IsEqualTo(expected.Length);
                await Assert.That(lines.Count(static line => line == "showpage")).IsEqualTo(eps ? 0 : expected.Length);
                await Assert.That(report.IsExact).IsTrue();
                await Assert.That((report with { Skipped = 1 }).IsExact).IsFalse();
                await Assert.That((report with { Approximated = 1 }).IsExact).IsFalse();
            },
            iter: Samples);
}
