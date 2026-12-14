// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the row shape before reading any column from the XMP schema table.</summary>
public sealed class PdfAXmpSchemaTableFuzzTests
{
    /// <summary>A partial row is a data error, even when it has no second column. Valid rows are separated by kind and leave the source open.</summary>
    [Test]
    public void SchemaTableRejectsRowsWithMissingColumns() =>
        Gen.Select(Gen.OneOf("P", "T", "?", "P\t12\tns\tname\tText", "T\t2\tType\tns\tfield\tText", "T\t1", "P\t"), Gen.Bool).Sample(static (row, missing) =>
        {
            using var source = new MemoryStream(Encoding.UTF8.GetBytes($"# Schema\n\n{row}\n"));
            try
            {
                var result = PdfAXmpSchemaTable.Read(missing ? null : source);
                return !missing && source.CanRead && result.Properties.Length + result.Fields.Length == 1 && (result.Properties.Length == 1) == row.StartsWith('P');
            }
            catch (InvalidDataException)
            {
                return missing || !row.EndsWith("Text", StringComparison.Ordinal);
            }
        });
}
