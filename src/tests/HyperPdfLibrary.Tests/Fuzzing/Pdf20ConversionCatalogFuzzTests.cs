// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between deprecated usage rights and certification signatures.</summary>
public sealed class Pdf20ConversionCatalogFuzzTests
{
    /// <summary>Catalog cleanup removes either usage rights key but keeps certification permissions.</summary>
    [Test]
    public void CertificationPermissionsAreKept() =>
        Gen.Bool.Sample(static newer =>
        {
            foreach (var key in new[] { newer ? "UR3" : "UR", "DocMDP" })
            {
                using var document = PdfDocumentReader.Open(Pdf20TestPdf.Permissions(key), null);
                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                Pdf20ConversionCatalog.Apply(session);
                var retained = document.Catalog.ContainsKey(KnownName.Perms);
                if (retained != (key == "DocMDP") || session.GetChanges().Any(static note => note.Clause == "12.8.2.3") == retained)
                {
                    return false;
                }
            }

            return true;
        });
}
