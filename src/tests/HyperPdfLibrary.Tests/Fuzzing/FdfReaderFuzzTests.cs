// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the FDF header, catalog and reader length limit independently.</summary>
public sealed class FdfReaderFuzzTests
{
    /// <summary>A correct header is not enough without an FDF dictionary; the exact length limit is inclusive.</summary>
    [Test]
    public void ValidFileNeedsHeaderDictionaryAndRoom() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (prefix, header, dictionary, fits) =>
        {
            var marker = header ? "FDF" : "PDF";
            var root = dictionary ? "/FDF << /Status (ok) >>" : "/Type /Catalog";
            var file = Encoding.ASCII.GetBytes($"{new string(' ', prefix)}%{marker}-1.2\n1 0 obj << {root} >> endobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF");
            try
            {
                var data = FdfReader.Read(file, new(file.Length - (fits ? 0 : 1)));
                return header && dictionary && fits && data.Status == "ok";
            }
            catch (PdfException ex)
            {
                return ex.Error == PdfError.Format && !(header && dictionary && fits);
            }
        });
}
