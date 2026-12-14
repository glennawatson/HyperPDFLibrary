// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which PrintField attributes can be written in each version of a tagged document.</summary>
public sealed class PdfTagPrintFieldFuzzTests
{
    /// <summary>Unchecked, checked and neutral are written under the spelling required by the effective output version.</summary>
    [Test]
    public void FieldRoleAndVersionControlTheAttributes() =>
        Gen.Select(Gen.Enum<PdfHeaderVersion>(), Gen.Enum<PdfHeaderVersion>(), Gen.Bool, Gen.Bool).Sample(static (header, catalog, form, described) =>
        {
            var builder = new PdfDocumentBuilder { Version = header };
            var version = catalog switch { PdfHeaderVersion.Pdf20 => "2.0", PdfHeaderVersion.Pdf17 => "1.7", _ => "1.4" };
            builder.CatalogEntries.Set(KnownName.Version, PdfValue.FromName(builder.Names.Intern(version)));
            var effective = header > catalog ? header : catalog;
            string?[] roles = [null, "cb", "rb", "pb", "tv", "lb", "bad"];
            string?[] states = [null, "on", "off", "neutral", "unknown"];
            foreach (var role in roles)
            {
                foreach (var state in states)
                {
                    var field = new PdfPrintFieldAttributes(role, state, described ? "Field Ω" : null);
                    if (!Matches(builder, field, effective, form))
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>Checks one field against the PDF 1.7 and 2.0 attribute tables.</summary>
    /// <param name="builder">The output document.</param>
    /// <param name="field">The attributes to check.</param>
    /// <param name="version">The effective PDF version.</param>
    /// <param name="form">Whether the containing element is a form.</param>
    /// <returns>Whether the writer accepts and preserves exactly the allowed attributes.</returns>
    private static bool Matches(PdfDocumentBuilder builder, PdfPrintFieldAttributes field, PdfHeaderVersion version, bool form)
    {
        var modern = version == PdfHeaderVersion.Pdf20;
        var allowed = form && version >= PdfHeaderVersion.Pdf17 && Permitted(field, modern);
        try
        {
            var pdf20 = PdfTagPrintField.Validate(builder, form ? PdfStructureType.Form : PdfStructureType.Paragraph, field);
            return allowed && pdf20 == modern && EntriesMatch(builder, field, modern);
        }
        catch (ArgumentException)
        {
            return !allowed;
        }
    }

    /// <summary>Checks the role and state combinations in the supported attribute tables.</summary>
    /// <param name="field">The proposed field attributes.</param>
    /// <param name="modern">Whether list boxes are supported.</param>
    /// <returns>Whether the combination is permitted.</returns>
    private static bool Permitted(PdfPrintFieldAttributes field, bool modern) =>
        field.Checked is not null
            ? field.Role is null or "cb" or "rb" && field.Checked is "on" or "off" or "neutral"
            : field.Role switch { "bad" => false, "lb" => modern, _ => true };

    /// <summary>Reads a serialized field's optional entries and checks the spelling of the checked state.</summary>
    /// <param name="builder">The document receiving the attributes.</param>
    /// <param name="field">The proposed field attributes.</param>
    /// <param name="modern">Whether the state key takes its PDF 2.0 spelling.</param>
    /// <returns>Whether the entries match the requested attributes.</returns>
    private static bool EntriesMatch(PdfDocumentBuilder builder, PdfPrintFieldAttributes field, bool modern)
    {
        var attributes = PdfTagPrintField.Create(builder, field);
        var names = builder.Names;
        var state = attributes.GetName(names.Intern(modern ? "Checked"u8 : "checked"u8));
        var role = attributes.GetName(names.Intern("Role"u8));
        return names.GetString(attributes.GetName(KnownName.O)) == "PrintField"
            && (role.IsNone ? null : names.GetString(role)) == field.Role && (state.IsNone ? null : names.GetString(state)) == field.Checked
            && !attributes.ContainsKey(names.Intern(modern ? "checked"u8 : "Checked"u8)) && attributes.GetText(names.Intern("Desc"u8)) == field.Description;
    }
}
