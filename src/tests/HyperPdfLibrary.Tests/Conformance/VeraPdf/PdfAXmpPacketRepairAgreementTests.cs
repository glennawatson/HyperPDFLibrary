// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Conformance.VeraPdf;

/// <summary>Compares the second read of damaged XMP against veraPDF's serialization rule, independently of its UTF-8 rule.</summary>
[NotInParallel(nameof(VeraPdfValidator))]
public sealed class PdfAXmpPacketRepairAgreementTests
{
    /// <summary>Reads the same damaged RDF in each encoding, with and without a byte order mark.</summary>
    /// <param name="cancellationToken">Stops file creation and validation.</param>
    /// <returns>The comparison.</returns>
    [Test]
    public async Task ControlRepairMatchesSerializationRule(CancellationToken cancellationToken)
    {
        var home = VeraPdfValidator.RequireHome();
        using var folder = new PdfAOutputFolder("xmp-control-repair");
        var expected = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var name in new[] { "utf-8", "utf-16", "utf-16BE", "utf-32", "utf-32BE" })
        {
            var encoding = Encoding.GetEncoding(name);
            const string packet = "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
                + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:format>before\u0001after</dc:format></rdf:Description></rdf:RDF>";
            foreach (var marked in new[] { true, false })
            {
                var body = encoding.GetBytes(packet);
                var bytes = marked ? [.. encoding.Preamble, .. body] : body;
                var path = Path.GetFullPath(Path.Combine(folder.Path, $"{name}-{marked}.pdf"));
                var pdf = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 20 20] >>",
                    MiniPdf.Stream("/Type /Metadata /Subtype /XML", Encoding.Latin1.GetString(bytes)));
                await File.WriteAllBytesAsync(path, pdf, cancellationToken);
                expected.Add(path, PdfAXmpPacketReader.Read(bytes).IsWellFormed);
            }
        }

        var jobs = await VeraPdfValidator.ValidateAsync(home, "2b", [.. expected.Keys], cancellationToken);
        using (Assert.Multiple())
        {
            foreach (var (path, isWellFormed) in expected)
            {
                var job = jobs[path];
                var passed = !job.Failures.Exists(static rule => rule.Clause == "6.6.2.1" && rule.TestNumber == "4");
                await Assert.That(isWellFormed).IsEqualTo(passed).Because($"{Path.GetFileName(path)}: {job.FailureSummary}");
            }
        }
    }
}
