// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks saved page trees and content through the standalone builder's sync and async entry points.</summary>
public sealed class PdfDocumentBuilderFuzzTests
{
    /// <summary>A quarter turn in degrees.</summary>
    private const int QuarterTurn = 90;

    /// <summary>Number of multi-page documents to write.</summary>
    private const int Samples = 16;

    /// <summary>Every output overload preserves reserved ids, form placement order and catalog entries.</summary>
    /// <param name="cancellationToken">Cancels the asynchronous save.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ReopenedPagesUseTheReservedObjects(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Pick(Enum.GetValues<PdfHeaderVersion>())),
            Gen.Const(shape.Flag()))).SampleAsync(
            async (number, version, info) =>
            {
                var builder = new PdfDocumentBuilder { Version = version };
                var key = builder.Names.Intern("Example");
                var id = builder.Reserve();
                var marker = PdfValue.FromInteger(number);
                builder.Set(id, marker);
                builder.CatalogEntries.Set(key, PdfValue.FromReference(id));
                await Assert.That(builder.Owner).IsNull();
                await Assert.That(builder.ExistingFontEmbedding).IsNull();
                var embedding = builder.FontEmbedding;
                await Assert.That(builder.ExistingFontEmbedding).IsSameReferenceAs(embedding);
                if (info)
                {
                    builder.InfoId = builder.Add(PdfValue.FromDictionary(new(null)));
                }

                var side = number + 1;
                PdfObjectId form;
                using (var content = default(PdfContentBuilder))
                {
                    content.Rectangle(0, 0, side, side);
                    content.Fill();
                    form = builder.Add(PdfValue.FromStream(content.ToFormXObject(null, new(0, 0, side, side), null)));
                }

                PdfFormPlacement[] placements = [new(form, Matrix3x2.CreateTranslation(number, 1)), new(form, Matrix3x2.Identity)];
                var plain = builder.AddSheet(side, side, placements);
                _ = builder.AddSheet(side, side, QuarterTurn, []);
                var custom = builder.AddSheet(side, side, 0, side, placements);
                var reserved = builder.Reserve();
                var page = new PdfDictionary(null);
                page.Set(KnownName.MediaBox, PdfValue.FromArray(new PdfRectangle(0, 0, side, side).ToArray(null)));
                _ = builder.AddPage(reserved, page);
                await using var sync = new MemoryStream();
                await using var asynchronous = new MemoryStream();
                builder.Save(sync);
                await builder.SaveAsync(asynchronous, cancellationToken);
                var file = builder.ToArray();
                await Assert.That(file.AsSpan().SequenceEqual(sync.ToArray())).IsTrue();
                await Assert.That(file.AsSpan().SequenceEqual(asynchronous.ToArray())).IsTrue();
                using var document = PdfDocumentReader.Open(file, null);
                var catalog = document.Catalog;
                await Assert.That(document.PageCount).IsEqualTo(builder.PageCount);
                await Assert.That(document.Objects.Size).IsEqualTo(builder.ObjectCount + 1);
                await Assert.That(catalog.GetInteger(document.Objects.Names.Intern("Example"))).IsEqualTo(number);
                await Assert.That(catalog.GetRaw(KnownName.Pages).AsReference()).IsEqualTo(PdfDocumentBuilder.PagesId);
                await Assert.That(builder.GetPageId(0)).IsEqualTo(plain);
                await Assert.That(builder.GetPageDictionary(builder.PageCount - 1)).IsSameReferenceAs(page);
                var lastSheet = StoreReading.GetDictionary(document.Objects, custom)!;
                await Assert.That(lastSheet.ContainsKey(KnownName.UserUnit)).IsEqualTo(side != 1);
                await Assert.That(lastSheet.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.XObject)!.Count).IsEqualTo(placements.Length);
                await Assert.That(document.Objects.Trailer.ContainsKey(KnownName.Info)).IsEqualTo(info);
            },
            iter: Samples);

    /// <summary>A sheet takes only a positive, finite user unit.</summary>
    [Test]
    public void SheetsNeedAPositiveFiniteUserUnit() =>
        Gen.OneOf(Gen.Const(float.NaN), Gen.Const(float.PositiveInfinity), Gen.Float.Special, Gen.Float[-1F, 1F]).Sample(static userUnit =>
        {
            var builder = new PdfDocumentBuilder();
            var valid = float.IsFinite(userUnit) && userUnit > 0;
            try
            {
                _ = builder.AddSheet(1, 1, 0, userUnit, []);
                return valid && builder.PageCount == 1;
            }
            catch (ArgumentOutOfRangeException)
            {
                return !valid && builder.PageCount == 0;
            }
        });

    /// <summary>Bad page arguments leave the builder and the caller's dictionary unchanged.</summary>
    [Test]
    public void FailedAddDoesNotReserveOrModifyAPage() =>
        Gen.Byte.Sample(static number =>
        {
            var builder = new PdfDocumentBuilder();
            var count = builder.ObjectCount;
            var page = new PdfDictionary(null);
            try
            {
                _ = builder.AddPage(null!);
                return false;
            }
            catch (ArgumentNullException)
            {
                if (builder.ObjectCount != count)
                {
                    return false;
                }
            }

            try
            {
                _ = builder.AddPage(new(count + number + 1, 0), page);
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return page.Count == 0 && builder.PageCount == 0 && builder.AddPage(page).Number == count + 1;
            }
        });
}
