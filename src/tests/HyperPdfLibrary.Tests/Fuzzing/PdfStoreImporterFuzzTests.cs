// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Copies every kind of value from one document into another.</summary>
public sealed class PdfStoreImporterFuzzTests
{
    /// <summary>The number of generated imports.</summary>
    private const int Samples = 5000;

    /// <summary>The object numbers referred to, some past the end of the file.</summary>
    private const int Numbers = 14;

    /// <summary>The number of depths tried.</summary>
    private const int DepthSamples = 200;

    /// <summary>A depth past the deepest the copy follows.</summary>
    private const int TooDeep = 80;

    /// <summary>The object number of the source's annotation.</summary>
    private const int Annotation = 4;

    /// <summary>The source objects.</summary>
    private static readonly string[] Source =
    [
        "<< /Type /Catalog /Pages 2 0 R /Keep [4 0 R 5 0 R 6 0 R 8 0 R] >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] >>",
        "<< /Subtype /Widget /Parent 5 0 R /StructParent 1 /StructParents 2 /Own /Name >>",
        "<< /Kids [4 0 R] /Missing null /Page 3 0 R /Gone 99 0 R >>",
        MiniPdf.Stream("/Own /Value /Self 6 0 R", "data"),
        "null",
        "[8 0 R 6 0 R 0 0 R /Own (text) 7 << /Parent 1 0 R /StructParent 3 >>]",
    ];

    /// <summary>Gets whether the source is encrypted, whether the widget keeps its parent, and whether it gets a new key.</summary>
    private static Gen<Plan> Plans =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Int[0, Numbers], Gen.Int[0, Numbers])
            .Select(static (encrypted, parent, key, first, second) => new Plan(encrypted, parent, key, first, second));

    /// <summary>A copy refers only to objects of the target.</summary>
    [Test]
    public void ImportedValuesStayInTheTarget()
    {
        var plain = MiniPdf.Build(Source);
        var protectedFile = EncryptionTestFiles.Encrypt(plain, new() { OwnerPassword = EncryptionTestFiles.OwnerPassword }, false);
        Plans.Sample(
            plan =>
            {
                using var source = PdfDocumentReader.Open(plan.Encrypted ? protectedFile : plain, null);
                using var target = PdfDocumentReader.Open(plain, null);
                using var transaction = PdfDocumentEditing.BeginEdit(target, "Import");
                var importer = new PdfStoreImporter(transaction, target.Objects, source.Objects, CancellationToken.None);
                importer.MapObject(new(plan.First, 0), new(1, 0));
                if (plan.Key)
                {
                    importer.SetStructParent(Annotation, 1);
                    var replacement = StoreReading.GetDictionary(source.Objects, new(Annotation, 0)) ?? source.Objects.Catalog;
                    ((IPdfCarrySink)importer).Override(Annotation, replacement, plan.Parent);
                }

                var value = importer.Import(PdfValue.FromReference(new(plan.Second, 0)));
                _ = importer.Import(StoreReading.GetObject(source.Objects, new((plan.Second % Source.Length) + 1, 0)));
                return value.IsNull || value.IsReference;
            },
            iter: Samples);
    }

    /// <summary>Values are copied as far as the nesting limit, and whatever is nested deeper is left out.</summary>
    [Test]
    public void ValuesPastTheDepthLimitAreDropped() =>
        Gen.Int[1, TooDeep].Sample(
            static depth =>
            {
                using var source = PdfDocumentReader.Open(MiniPdf.Build(Source), null);
                using var target = PdfDocumentReader.Open(MiniPdf.Build(Source), null);
                using var transaction = PdfDocumentEditing.BeginEdit(target, "Deep");
                var importer = new PdfStoreImporter(transaction, target.Objects, source.Objects, CancellationToken.None);
                var value = PdfValue.FromInteger(depth);
                for (var i = 0; i < depth; i++)
                {
                    value = PdfValue.FromArray(new(source.Objects, [value]));
                }

                var copy = importer.Import(value);
                var levels = 0;
                while (copy.AsArray() is { Count: 1 } array)
                {
                    copy = array.GetRaw(0);
                    levels++;
                }

                return depth <= PdfLimits.MaxNesting
                    ? levels == depth && copy.AsInteger() == depth
                    : levels == PdfLimits.MaxNesting + 1 && copy.IsNull;
            },
            iter: DepthSamples);

    /// <summary>One import.</summary>
    /// <param name="Encrypted">Whether the source is encrypted.</param>
    /// <param name="Parent">Whether a replaced annotation keeps its parent.</param>
    /// <param name="Key">Whether the annotation gets a new structure key.</param>
    /// <param name="First">The source object mapped before the copy.</param>
    /// <param name="Second">The source object copied.</param>
    private sealed record Plan(bool Encrypted, bool Parent, bool Key, int First, int Second);
}
