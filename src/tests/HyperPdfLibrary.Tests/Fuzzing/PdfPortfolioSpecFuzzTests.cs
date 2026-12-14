// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Portfolio;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks portfolio edits against the collection that readers see.</summary>
public sealed class PdfPortfolioSpecFuzzTests
{
    /// <summary>The number of portfolio edits to sample.</summary>
    private const int Samples = 100;

    /// <summary>An invalid replacement does not remove a previously installed collection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task RejectsInvalidReplacementsWithoutRemovingCollection() =>
        Gen.Select(Gen.Bool, Gen.Int).SampleAsync(
            static async (ascending, order) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var field = new PdfPortfolioField("A", "S", "Field", order, true, false);
                var valid = new PdfPortfolioSpec([field]);
                PdfDocumentPortfolioEditing.SetPortfolio(document, valid);
                PdfPortfolioSpec[] invalid =
                [
                    valid with { View = "Other" },
                    valid with { Schema = [field, field] },
                    valid with { Schema = [field with { Key = string.Empty }] },
                    valid with { Schema = [field with { Name = " " }] },
                    valid with { Schema = [field with { Subtype = "Other" }] },
                    valid with { Sort = [new("Missing", ascending)] },
                    valid with { InitialDocument = "missing" },
                ];
                foreach (var spec in invalid)
                {
                    await Assert.That(() => PdfDocumentPortfolioEditing.SetPortfolio(document, spec)).Throws<ArgumentException>();
                    await Assert.That(PdfDocumentPortfolio.GetPortfolio(document)!.Schema.Single()).IsEqualTo(field);
                }
            },
            iter: Samples);

    /// <summary>Field flags, initial views, attachment keys and sort directions survive a portfolio edit.</summary>
    /// <param name="cancellationToken">Cancels the document edits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadersObserveEachEdit(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int, Gen.Bool, Gen.Bool, Gen.OneOf("D", "T", "H")).SampleAsync(
            async (order, visible, editable, view) =>
            {
                using var document = StructureDocuments.Open("/Names << /EmbeddedFiles << /Names [(file) 4 0 R] >> >>", "<< /F (file) >>");
                var spec = new PdfPortfolioSpec([new("Value", "S", "Field", order, visible, editable)])
                { View = view, InitialDocument = "file", Sort = [new("Value", visible)] };
                await PdfDocumentPortfolioEditing.SetPortfolioAsync(document, spec, cancellationToken);
                var portfolio = PdfDocumentPortfolio.GetPortfolio(document)!;
                await Assert.That(portfolio.Schema.Single()).IsEqualTo(spec.Schema.Single());
                await Assert.That(portfolio.Sort.Single()).IsEqualTo(spec.Sort.Single());
                await Assert.That(portfolio.InitialDocument).IsEqualTo(spec.InitialDocument);
                await Assert.That(portfolio.View).IsEqualTo(view);
                await Assert.That(PdfDocumentPortfolio.IsPortfolio(document)).IsTrue();
                await Assert.That(await PdfDocumentPortfolioEditing.RemovePortfolioAsync(document, cancellationToken)).IsTrue();
                await Assert.That(PdfDocumentPortfolioEditing.RemovePortfolio(document)).IsFalse();
                await Assert.That(PdfDocumentPortfolio.GetPortfolio(document)).IsNull();
            },
            iter: Samples);
}
