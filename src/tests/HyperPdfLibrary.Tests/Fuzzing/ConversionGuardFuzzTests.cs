// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

extern alias PdfLibrary;

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Syntax;
using Required = PdfLibrary::HyperPdfLibrary.Objects.Required;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the guards of the PDF/A repair and conversion, and the required-value accessors.</summary>
public sealed class ConversionGuardFuzzTests
{
    /// <summary>The deepest nesting sampled.</summary>
    private const int DeepestNesting = 128;

    /// <summary>The object number of the layer.</summary>
    private const int Layer = 2;

    /// <summary>The size of the cross-reference table.</summary>
    private const int TableSize = 3;

    /// <summary>Only a password or certificate failure means the file is locked.</summary>
    [Test]
    public void OnlyMissingCredentialsLockAFile() =>
        Gen.Enum<PdfError>().Sample(static error =>
            PdfAClaimRepairs.IsLocked(new(error, "failed")) == (error is PdfError.Password or PdfError.Certificate));

    /// <summary>Layer arrays are walked to the nesting limit and no further, and a listed reference is walked once.</summary>
    [Test]
    public void LayerOrderWalkStopsAtTheNestingLimit() =>
        Gen.Int[PdfLimits.MaxNesting + 1, DeepestNesting].Sample(
            static depth =>
            {
                var file = new RawPdf()
                    .Object(1, "<< /Type /Catalog >>")
                    .Object(Layer, "<< /Type /OCG /Name (layer) >>")
                    .Table(TableSize, "/Root 1 0 R")
                    .ToArray();
                using var document = PdfDocumentReader.Open(file, null);
                var layer = PdfValue.FromReference(new(Layer, 0));
                var order = new PdfArray(null, [layer, layer]);
                var deep = new PdfArray(null, [layer]);
                for (var i = 0; i < depth; i++)
                {
                    deep = new(null, [PdfValue.FromArray(deep)]);
                }

                HashSet<int> listed = [];
                PdfAConversionLayers.Collect(document.Objects, order, listed, 0);
                HashSet<int> buried = [];
                PdfAConversionLayers.Collect(document.Objects, deep, buried, 0);
                return listed.Count == 1 && buried.Count == 0;
            },
            iter: 2);

    /// <summary>A present value comes back, and a missing one is a PDF error.</summary>
    [Test]
    public void RequiredValuesMustBePresent() =>
        Gen.Select(Gen.Int, Gen.String).Sample(static (number, text) =>
            Required.Value((int?)number) == number && ReferenceEquals(Required.Value(text), text)
            && IsMissing(static () => _ = Required.Value((int?)null))
            && IsMissing(static () => _ = Required.Value((string?)null)));

    /// <summary>Gets whether a value is reported as missing.</summary>
    /// <param name="action">The access.</param>
    /// <returns>Whether it threw a PDF error.</returns>
    private static bool IsMissing(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (PdfException)
        {
            return true;
        }
    }
}
