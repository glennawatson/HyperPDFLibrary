// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the permission read from a signature field and its value against a plain model.</summary>
public sealed class PdfSignatureEffectsFuzzTests
{
    /// <summary>The level a certification grants when its transform names none.</summary>
    private const int DefaultLevel = 2;

    /// <summary>The strictest and loosest certification levels.</summary>
    private const int Loosest = 3;

    /// <summary>The signature value is object 5 of the built file.</summary>
    private const int ValueNumber = 5;

    /// <summary>The permission of an unchanged document combines the DocMDP transform, /Perms and the field's lock.</summary>
    [Test]
    public void PermissionMatchesTheModel() =>
        Gen.Select(Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool), Gen.Int[-1, Loosest + 1].Nullable(), Gen.Int[0, Loosest].Nullable(), Gen.Bool, Gen.Bool).Sample(
            static (field, transform, locked, hasTransform, incremental) =>
            {
                var (hasForm, signed, certified) = field;
                using var document = PdfDocumentReader.Open(Build(hasForm, signed, certified, transform, locked, hasTransform), null);
                var report = PdfSignatureEffects.Analyze(document, incremental);
                if (!hasForm)
                {
                    return report.Signatures.Count == 0;
                }

                var certification = signed && certified ? DefaultLevel : 0;
                var docMdp = hasTransform ? Math.Clamp(transform ?? DefaultLevel, 1, Loosest) : certification;
                var lockLevel = signed ? locked ?? 0 : 0;
                var permission = docMdp == 0 || lockLevel == 0 ? Math.Max(docMdp, lockLevel) : Math.Clamp(Math.Min(docMdp, lockLevel), 1, Loosest);
                var effect = report.Signatures.Single();
                return effect.IsSigned == signed && effect.IsCertification == (docMdp != 0) && effect.Permission == permission
                    && effect.KeepsSignedBytes == (incremental && signed) && effect.LockedFieldsChanged.Count == 0;
            });

    /// <summary>Builds a file with one signature field.</summary>
    /// <param name="hasForm">Whether the catalog names a form.</param>
    /// <param name="signed">Whether the value holds signature bytes.</param>
    /// <param name="certified">Whether <c>/Perms</c> names the value.</param>
    /// <param name="transform">The transform's <c>/P</c>, or <see langword="null"/> for no parameter dictionary.</param>
    /// <param name="locked">The lock's <c>/P</c>, or <see langword="null"/> for no lock.</param>
    /// <param name="hasTransform">Whether the value has a DocMDP transform.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(bool hasForm, bool signed, bool certified, int? transform, int? locked, bool hasTransform)
    {
        var form = hasForm ? " /AcroForm << /Fields [4 0 R] >>" : string.Empty;
        var perms = certified ? $" /Perms << /DocMDP {ValueNumber} 0 R >>" : string.Empty;
        var parameters = transform is { } level ? $" /TransformParams << /P {level.ToString(CultureInfo.InvariantCulture)} >>" : string.Empty;
        var reference = hasTransform ? $" /Reference [<< /TransformMethod /DocMDP{parameters} >>]" : string.Empty;
        var lockEntry = locked is { } lockLevel ? $" /Lock << /P {lockLevel.ToString(CultureInfo.InvariantCulture)} >>" : string.Empty;
        var contents = signed ? " /Contents <00>" : string.Empty;
        return MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R{form}{perms} >>",
            "<< /Type /Pages /Count 0 /Kids [] >>",
            "null",
            $"<< /FT /Sig /T (s) /V {ValueNumber} 0 R{lockEntry} >>",
            $"<< /Type /Sig{contents}{reference} >>");
    }
}
