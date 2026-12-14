// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Signs files whose forms, fields, widgets and permissions are laid out in every way.</summary>
public sealed class PdfSignatureFieldShapeFuzzTests
{
    /// <summary>The number of generated files; each is signed for real.</summary>
    private const int Samples = 60;

    /// <summary>The box of a visible signature.</summary>
    private static readonly PdfRectangle VisibleBox = new(20, 20, 200, 80);

    /// <summary>Where the signature field's widget is.</summary>
    private enum Widget
    {
        /// <summary>One dictionary is both the field and its widget.</summary>
        Merged = 0,

        /// <summary>The widget is a child of the field.</summary>
        Child = 1,

        /// <summary>The field has no widget.</summary>
        None = 2,

        /// <summary>There is no field, so signing adds one.</summary>
        NoField = 3,
    }

    /// <summary>Every layout signs and the signature checks out.</summary>
    [Test]
    public void EveryFieldLayoutSigns() =>
        Gen.Select(Gen.Enum<Widget>(), Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (widget, indirectForm, indirectFields, permissions, certify, visible) =>
            {
                var file = Build(new(widget, indirectForm, indirectFields, permissions));
                var options = new PdfSigningOptions
                {
                    FieldName = widget == Widget.NoField ? null : "Approval",
                    Certification = certify ? PdfMdpPermission.FormFillAndSign : PdfMdpPermission.None,
                    Appearance = visible ? new() { Rectangle = VisibleBox } : null,
                };
                var signed = SigningFixtures.Sign(file, SignatureFixtures.Signer, options);
                return SigningFixtures.Validate(signed, SignatureFixtures.Signer)[0].SignatureValid;
            },
            iter: Samples);

    /// <summary>A page written inside the page tree cannot take a new signature field in an update.</summary>
    [Test]
    public void ADirectPageIsRefused() =>
        Gen.Select(Gen.Int[1, 1000], Gen.Int[1, 1000]).Sample(
            static (width, height) =>
            {
                var file = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    $"<< /Type /Pages /Kids [<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] >>] /Count 1 >>");
                try
                {
                    _ = SigningFixtures.Sign(file, SignatureFixtures.Signer, new());
                    return false;
                }
                catch (PdfSigningRefusedException)
                {
                    return true;
                }
            },
            iter: 1 + 1);

    /// <summary>Builds a file.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Layout layout)
    {
        const string fieldsObject = "7 0 R";
        const string formObject = "6 0 R";
        var listed = layout.Widget == Widget.NoField ? string.Empty : "4 0 R";
        var fields = layout.IndirectFields ? fieldsObject : $"[{listed}]";
        var form = $"<< /Fields {fields} >>";
        var permissions = layout.Permissions ? "/Perms << /UR3 << /Type /Sig >> >>" : string.Empty;
        var annotations = layout.Widget switch
        {
            Widget.Merged => "/Annots [4 0 R]",
            Widget.Child => "/Annots [5 0 R]",
            _ => string.Empty,
        };
        const string placed = "/Type /Annot /Subtype /Widget /Rect [20 20 200 80] /F 4 /P 3 0 R";
        var field = layout.Widget switch
        {
            Widget.Merged => $"<< {placed} /FT /Sig /T (Approval) >>",
            Widget.Child => "<< /FT /Sig /T (Approval) /Kids [5 0 R] >>",
            _ => "<< /FT /Sig /T (Approval) >>",
        };

        return MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm {(layout.IndirectForm ? formObject : form)} {permissions} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> {annotations} >>",
            field,
            $"<< {placed} /Parent 4 0 R >>",
            form,
            $"[{listed}]");
    }

    /// <summary>How a file is laid out.</summary>
    /// <param name="Widget">Where the widget is.</param>
    /// <param name="IndirectForm">Whether the form is its own object.</param>
    /// <param name="IndirectFields">Whether the field list is its own object.</param>
    /// <param name="Permissions">Whether the catalog already has permissions.</param>
    private sealed record Layout(Widget Widget, bool IndirectForm, bool IndirectFields, bool Permissions);
}
