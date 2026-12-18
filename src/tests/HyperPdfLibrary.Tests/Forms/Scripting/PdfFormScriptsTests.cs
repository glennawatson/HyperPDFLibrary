// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms.Scripting;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Forms.Scripting;

/// <summary>Checks the scripts of a page's form fields are read as scripts the sandbox can run.</summary>
public sealed class PdfFormScriptsTests
{
    /// <summary>The number of fields on the page that have a script.</summary>
    private const int Fields = 6;

    /// <summary>The page with the form.</summary>
    private const int FormPage = 0;

    /// <summary>Each field's four scripts are recognised as the built-in function they call.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReadsEachFieldsScripts()
    {
        using var document = PdfDocumentReader.Open(TestPdf.CreateCalculatedForm(), null);
        var scripts = new List<FieldScripts>();

        PdfFormScripts.GetFieldScripts(document, FormPage, scripts);
        var byName = scripts.ToDictionary(static s => s.Name, StringComparer.Ordinal);

        await Assert.That(scripts.Count).IsEqualTo(Fields);
        await Assert.That(byName["Price"].Keystroke.Function).IsEqualTo(FormScriptFunction.Number);
        await Assert.That(byName["Total"].Calculate.Function).IsEqualTo(FormScriptFunction.Simple);
        await Assert.That(byName["Total"].Calculate.Fields).IsEquivalentTo(["Price", "Quantity"]);
        await Assert.That(byName["Tax"].Calculate.Expression).IsEqualTo("Total * 0.1");
        await Assert.That(byName["Percent"].Validate.Function).IsEqualTo(FormScriptFunction.Range);
        await Assert.That(byName["Date"].Format.Text(0, string.Empty)).IsEqualTo("dd/mm/yyyy");
    }

    /// <summary>A page out of range adds nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task APageOutOfRangeAddsNothing()
    {
        using var document = PdfDocumentReader.Open(TestPdf.CreateCalculatedForm(), null);
        var scripts = new List<FieldScripts>();

        PdfFormScripts.GetFieldScripts(document, -1, scripts);
        PdfFormScripts.GetFieldScripts(document, document.PageCount, scripts);

        await Assert.That(scripts).IsEmpty();
    }

    /// <summary>A page whose fields have no scripts adds nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task AFormWithoutScriptsAddsNothing()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var scripts = new List<FieldScripts>();

        PdfFormScripts.GetFieldScripts(document, FormPage, scripts);

        await Assert.That(scripts).IsEmpty();
    }

    /// <summary>A missing document or list is refused up front.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NullsAreRefused()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);

        await Assert.That(static () => PdfFormScripts.GetFieldScripts(null!, FormPage, [])).Throws<ArgumentNullException>();
        await Assert.That(() => PdfFormScripts.GetFieldScripts(document, FormPage, null!)).Throws<ArgumentNullException>();
    }
}
