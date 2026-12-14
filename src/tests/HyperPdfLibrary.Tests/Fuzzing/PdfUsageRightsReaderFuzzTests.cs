// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that usage-rights categories keep their separate ordered lists.</summary>
public sealed class PdfUsageRightsReaderFuzzTests
{
    /// <summary>Missing arrays mean no grants and grants stay with their own category.</summary>
    [Test]
    public void RightsAndMessageRoundTripIndependently() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (suffix, restricted, hasMessage) =>
        {
            var names = new PdfNameTable();
            var parameters = new PdfDictionary(null);
            string[] categories = ["Document", "Annots", "Form", "Signature", "EF"];
            var message = $"Rights {suffix}";
            if (hasMessage)
            {
                parameters.Set(names.Intern("Msg"), PdfValue.FromString(Encoding.ASCII.GetBytes(message)));
            }

            parameters.Set(KnownName.P, PdfValue.FromBoolean(restricted));
            foreach (var category in categories)
            {
                PdfValue[] values = [PdfValue.FromName(names.Intern(category)), PdfValue.FromName(names.Intern($"{category}{suffix}"))];
                parameters.Set(names.Intern(category), PdfValue.FromArray(new(null, values)));
            }

            var rights = PdfUsageRightsReader.Read(parameters, names);
            string[][] fields = [rights.Document, rights.Annotations, rights.Form, rights.Signature, rights.EmbeddedFiles];
            return fields.Select((values, i) => values.SequenceEqual([categories[i], $"{categories[i]}{suffix}"])).All(static matches => matches)
                && rights.RestrictsOtherRights == restricted && rights.Message == (hasMessage ? message : null)
                && PdfUsageRightsReader.Read(new(null), names).Document.Length == 0;
        });
}
