// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Writing;

/// <summary>Checks sheets of placed forms built by <see cref="PdfDocumentBuilder"/>, and saving them.</summary>
public sealed class PdfDocumentBuilderTests
{
    /// <summary>The side of the test sheet.</summary>
    private const float Side = 100F;

    /// <summary>The page rotation of the test sheet.</summary>
    private const int Quarter = 90;

    /// <summary>The user unit of the test sheet.</summary>
    private const float DoubleUnit = 2F;

    /// <summary>A sheet draws each form through its transform, with its rotation and user unit, and saves to a stream.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SheetsDrawTheirFormsWithRotationAndUnit()
    {
        var builder = new PdfDocumentBuilder();
        var form = AddForm(builder);
        PdfFormPlacement[] placements = [new(form, Matrix3x2.Identity), new(form, Matrix3x2.CreateTranslation(Side / DoubleUnit, 0F))];

        _ = builder.AddSheet(Side, Side, Quarter, DoubleUnit, placements);
        await using var stream = new MemoryStream();
        builder.Save(stream);
        using var document = PdfDocumentReader.Open(stream.ToArray(), null);
        var page = PdfDocumentPages.GetPage(document, 0).Dictionary;

        await Assert.That(builder.ObjectCount).IsGreaterThan(1);
        await Assert.That(page.GetInteger(KnownName.Rotate)).IsEqualTo(Quarter);
        await Assert.That(page.GetSingle(KnownName.UserUnit)).IsEqualTo(DoubleUnit);
        await Assert.That(PdfDocumentPages.GetPage(document, 0).Resources!.GetDictionary(KnownName.XObject)!.Count).IsEqualTo(placements.Length);
    }

    /// <summary>A sheet with no rotation and a unit of one writes neither.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PlainSheetsWriteNoRotationOrUnit()
    {
        var builder = new PdfDocumentBuilder();
        _ = builder.AddSheet(Side, Side, [new(AddForm(builder), Matrix3x2.Identity)]);

        using var document = PdfDocumentReader.Open(builder.ToArray(), null);
        var page = PdfDocumentPages.GetPage(document, 0).Dictionary;

        await Assert.That(page.ContainsKey(KnownName.Rotate)).IsFalse();
        await Assert.That(page.ContainsKey(KnownName.UserUnit)).IsFalse();
    }

    /// <summary>A user unit that is not a finite number is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnitsThatAreNotFiniteAreRefused() =>
        await Assert.That(static () => new PdfDocumentBuilder().AddSheet(Side, Side, 0, float.PositiveInfinity, [])).Throws<ArgumentOutOfRangeException>();

    /// <summary>Saving to no stream is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SavingToNoStreamIsRefused() =>
        await Assert.That(static () => new PdfDocumentBuilder().Save(null!)).Throws<ArgumentNullException>();

    /// <summary>Adds a form that fills a square.</summary>
    /// <param name="builder">The document.</param>
    /// <returns>The form's id.</returns>
    private static PdfObjectId AddForm(PdfDocumentBuilder builder)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.XObject));
        dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Form));
        dictionary.Set(KnownName.BBox, PdfValue.FromArray(PdfArray.FromNumbers(null, [0, 0, Side, Side])));
        return builder.Add(PdfValue.FromStream(new(dictionary, "0 0 10 10 re f"u8.ToArray())));
    }
}
