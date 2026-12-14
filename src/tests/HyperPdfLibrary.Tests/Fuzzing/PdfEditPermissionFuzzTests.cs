// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the level read from the certification and which combinations of edits it allows.</summary>
public sealed class PdfEditPermissionFuzzTests
{
    /// <summary>The level used when a certification signature has no explicit permission.</summary>
    private const int DefaultLevel = 2;

    /// <summary>The first level allowing annotations.</summary>
    private const int AnnotationLevel = 3;

    /// <summary>A valid transform overrides the default; unrelated entries do not. Uncertified documents are unrestricted.</summary>
    [Test]
    public void ReferenceSelectsPermission() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Int, Gen.Byte).Sample(static (certified, hasReference, number, mask) =>
        {
            var permission = number.ToString(CultureInfo.InvariantCulture);
            var reference = hasReference ? $"/Reference [null << /TransformMethod /Other >> << /TransformMethod /DocMDP /TransformParams << /P {permission} >> >>]" : string.Empty;
            using var doc = StructureDocuments.Open(certified ? $"/Perms << /DocMDP << {reference} >> >>" : string.Empty);
            var level = hasReference ? Math.Clamp(number, 1, AnnotationLevel) : DefaultLevel;
            if (!certified)
            {
                level = 0;
            }

            const PdfChangeKinds known = PdfChangeKinds.FormFill | PdfChangeKinds.Signing | PdfChangeKinds.Metadata | PdfChangeKinds.Annotations | PdfChangeKinds.Other | PdfChangeKinds.PageChanges;
            var kinds = (PdfChangeKinds)mask & known;
            var accepted = PdfChangeKinds.None;
            if (level >= DefaultLevel)
            {
                accepted |= PdfChangeKinds.FormFill | PdfChangeKinds.Signing | PdfChangeKinds.Metadata;
            }

            if (level == AnnotationLevel)
            {
                accepted |= PdfChangeKinds.Annotations;
            }

            const string action = "edit the document";
            if (certified && (kinds & ~accepted) != 0)
            {
                var error = Assert.Throws<InvalidOperationException>(() => PdfEditPermission.Require(doc, kinds, action));
                return error.Message.Contains(action, StringComparison.Ordinal) && PdfEditPermission.GetCertificationLevel(doc) == level;
            }

            PdfEditPermission.Require(doc, kinds, action);
            return PdfEditPermission.GetCertificationLevel(doc) == level;
        });

    /// <summary>Missing transform parameters and arrays without a certification transform both use the standard default.</summary>
    [Test]
    public void MissingTransformParametersUseDefaultLevel() =>
        Gen.Bool.Sample(static matching =>
        {
            using var doc = StructureDocuments.Open($"/Perms << /DocMDP << /Reference [<< /TransformMethod /{(matching ? "DocMDP" : "FieldMDP")} >>] >> >>");
            return PdfEditPermission.GetCertificationLevel(doc) == DefaultLevel;
        });
}
