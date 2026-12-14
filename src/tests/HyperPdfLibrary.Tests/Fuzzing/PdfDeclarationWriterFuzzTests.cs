// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that editing a declarations bag preserves the association between a profile and its claims.</summary>
public sealed class PdfDeclarationWriterFuzzTests
{
    /// <summary>The number of claimants that forces the parser's rented array to grow.</summary>
    private const int Many = 25;

    /// <summary>A string one character longer than the allowed field length.</summary>
    private const int TooLong = 2049;

    /// <summary>The samples per declaration property.</summary>
    private const int Samples = 64;

    /// <summary>Adding and removing declarations preserves distinct claim arrays, including empty ones.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    [Test]
    public void EditProfilesIndependently(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.OneOf([0, 1, Many]), Gen.Bool).Sample(
            (id, count, embedded) =>
            {
                var profile = string.Create(CultureInfo.InvariantCulture, $"urn:test:first:{id}");
                var report = embedded ? "#ef=report & notes.pdf" : "https://example.org/file?a=1&b=2";
                var claim = new PdfDeclarationClaim("A & B", "2024-02", null, report);
                var first = new PdfDeclaration(profile, [.. Enumerable.Repeat(claim, count)]);
                var second = new PdfDeclaration("urn:test:second", [new(null, null, "credentials", null)]);
                PdfDeclarationWriter.Validate(first);
                PdfDeclarationWriter.Validate(second);
                var original = """<r:RDF xmlns:r="http://www.w3.org/1999/02/22-rdf-syntax-ns#"></r:RDF>"""u8.ToArray();
                var one = PdfDeclarationWriter.Add(original, first)!;
                var both = PdfDeclarationWriter.Add(one, second)!;
                var snapshot = XmpParser.Parse(both, cancellationToken);
                var remaining = PdfDeclarationWriter.Remove(both, profile)!;
                var last = XmpParser.Parse(remaining, cancellationToken).Declarations.Single();
                return PdfDeclarationWriter.Holds(both, profile) && !PdfDeclarationWriter.Holds(remaining, profile)
                    && snapshot.Declarations[0].ConformsTo == profile && snapshot.Declarations[0].ClaimData.SequenceEqual(first.ClaimData)
                    && last.ConformsTo == second.ConformsTo && last.ClaimData.SequenceEqual(second.ClaimData)
                    && !PdfDeclarationWriter.HasExtensionSchema(both) && PdfDeclarationWriter.HasExtensionSchema(">http://pdfa.org/declarations/<"u8)
                    && PdfDeclarationWriter.ExtensionSchema.ValueTypes.Length > 0;
            },
            iter: Samples);

    /// <summary>Invalid profiles, dates, claimant strings and report references are refused.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task InvalidFieldsAreRefused() =>
        Gen.Byte.SampleAsync(
            static async id =>
            {
                var longText = new string('A', TooLong);
                var invalidControl = string.Create(CultureInfo.InvariantCulture, $"X\0{id}");
                var relative = string.Create(CultureInfo.InvariantCulture, $"invalid/{id}");
                var claim = new PdfDeclarationClaim(null, null, null, null);
                foreach (var invalid in new[] { string.Empty, relative, "https://example.org/a b", invalidControl, longText })
                {
                    await Assert.That(() => PdfDeclarationWriter.Validate(new(invalid, []))).Throws<ArgumentException>();
                }

                PdfDeclarationClaim[] invalidClaims = [claim with { ClaimBy = invalidControl }, claim with { ClaimCredentials = longText }, claim with { ClaimDate = relative },
                    claim with { ClaimReport = relative }, claim with { ClaimReport = "#ef=" }, claim with { ClaimReport = $"#ef={invalidControl}" }, claim with { ClaimReport = longText }];
                foreach (var invalid in invalidClaims)
                {
                    await Assert.That(() => PdfDeclarationWriter.Validate(new("urn:test:profile", [invalid]))).Throws<ArgumentException>();
                }
            },
            iter: Samples);

    /// <summary>Edits return no bytes when the packet offers no safe insertion point or matched declaration.</summary>
    [Test]
    public void CannotEditUnmatchedXml() =>
        Gen.Byte.Sample(
            static id =>
            {
                var profile = string.Create(CultureInfo.InvariantCulture, $"urn:example:{id}");
                var decl = new PdfDeclaration(profile, []);
                string[] cannotAdd = ["<root/>", "<rdf:RDF></rdf:RDF>", "<pdfd:declarations>", "<pdfd:declarations></pdfd:declarations>"];
                string[] cannotRemove = ["<root/>", $"<p:conformsTo>{profile}</p:conformsTo>", $"<rdf:li><p:conformsTo>{profile}</p:conformsTo>",
                    $"<rdf:li><p:conformsTo>{profile}</p:conformsTo><rdf:li></rdf:li>",
                    $"<rdf:li></rdf:li><p:conformsTo>{profile}</p:conformsTo>", $"<unclosed><rdf:li><p:conformsTo>{profile}</p:conformsTo></rdf:li>"];
                return Array.TrueForAll(cannotAdd, xml => PdfDeclarationWriter.Add(Encoding.UTF8.GetBytes(xml), decl) is null)
                    && Array.TrueForAll(cannotRemove, xml => PdfDeclarationWriter.Remove(Encoding.UTF8.GetBytes(xml), profile) is null);
            },
            iter: Samples);
}
