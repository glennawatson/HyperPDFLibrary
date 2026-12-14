// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that rule references retain their level and that damaged catalogs cannot silently report a pass.</summary>
public sealed class PdfARuleCatalogFuzzTests
{
    /// <summary>A valid level reference identifies the row's rule and the exact clause and test number.</summary>
    [Test]
    public void RuleRowsKeepTheOriginalReference() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.UInt).Sample(static (level, number) =>
        {
            var code = new PdfAClaim(PdfALevels.Part(level), PdfALevels.Conformance(level), null).Label;
            var clause = number.ToString(CultureInfo.InvariantCulture);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"0\t{code}:{clause}:1\tDescription"));
            var table = PdfARuleCatalog.Load(stream);
            return table.Descriptions is ["Description"] && table.ByLevel[(int)level] is [var reference] && reference == new PdfARuleReference(0, clause, "1")
                && PdfARuleCatalog.EncryptionReference(PdfARuleCatalog.For(level)).Rule == PdfARule.Encryption;
        });

    /// <summary>Missing, out-of-order, unnumbered or malformed references fail before a catalog can be used.</summary>
    [Test]
    public void DamagedRowsAreNotRules() =>
        Gen.OneOf(null, "zero", "x\t4:clause:1\ttext", "1\t4:clause:1\ttext", "0\t4:clause\ttext", "0\tZ:clause:1\ttext").Sample(static row =>
        {
            using var stream = row is null ? null : new MemoryStream(Encoding.UTF8.GetBytes(row));
            try
            {
                _ = PdfARuleCatalog.Load(stream);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        });

    /// <summary>An incomplete rule list cannot classify an encrypted file as conforming.</summary>
    [Test]
    public void EncryptionRuleIsRequired() =>
        Gen.Enum<PdfARule>().Where(static rule => rule != PdfARule.Encryption).Sample(static other =>
        {
            try
            {
                _ = PdfARuleCatalog.EncryptionReference([new(other, "x", "1")]);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        });
}
