// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Maps and unmaps generated tag types against role maps that are absent, looping or very deep.</summary>
public sealed class PdfStructureRoleMapFuzzTests
{
    /// <summary>The number of generated changes.</summary>
    private const int Samples = 5000;

    /// <summary>A name longer than a role may be.</summary>
    private const int TooLong = 200;

    /// <summary>More mappings than a cycle check follows.</summary>
    private const int DeepChain = 70;

    /// <summary>The type names tried.</summary>
    private static readonly string[] Names = [string.Empty, "P", "Div", "Own", "Other", "has space", "tab\there", "bad\u0001", new('a', TooLong), "Link0"];

    /// <summary>The structure trees a document starts with.</summary>
    private static readonly string[] Catalogs =
    [
        string.Empty,
        "/StructTreeRoot << /Type /StructTreeRoot >>",
        "/StructTreeRoot << /RoleMap << /P /Own /Div /Other /Other /Div >> >>",
        $"/StructTreeRoot << /RoleMap << {Chain()} >> >>",
    ];

    /// <summary>A change is made or refused with a reason.</summary>
    [Test]
    public void ChangesAreMadeOrRefused() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Range(0, Catalogs.Length - 1)),
            Gen.Const(shape.Range(0, Names.Length - 1)),
            Gen.Const(shape.Range(0, Names.Length - 1)))).Sample(
            static (catalog, type, mapsTo) =>
            {
                using var document = StructureDocuments.Open(Catalogs[catalog]);
                var before = PdfDocumentStructureEditing.GetRoleMap(document).Length;
                try
                {
                    PdfDocumentStructureEditing.SetRoleMapping(document, Names[type], Names[mapsTo]);
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException)
                {
                    return PdfDocumentStructureEditing.GetRoleMap(document).Length == before;
                }

                return PdfDocumentStructureEditing.RemoveRoleMapping(document, Names[type]);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>An untagged document has no role map to remove from, whatever the name.</summary>
    [Test]
    public void AnUntaggedDocumentRefusesRemoval() =>
        Gen.Select(Gen.Char['A', 'z'].Where(char.IsAsciiLetter).Array[1, DeepChain], Gen.Bool).Sample(
            static (letters, marked) =>
            {
                using var document = StructureDocuments.Open(marked ? "/MarkInfo << /Marked true >>" : string.Empty);
                try
                {
                    _ = PdfDocumentStructureEditing.RemoveRoleMapping(document, new(letters));
                    return false;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            },
            iter: Samples);

    /// <summary>Writes a chain of mappings from P through many custom types.</summary>
    /// <returns>The entries.</returns>
    private static string Chain()
    {
        var entries = new StringBuilder("/P /Link0 /Div /Link0 ");
        for (var i = 0; i < DeepChain; i++)
        {
            _ = entries.Append("/Link").Append(i).Append(" /Link").Append(i + 1).Append(' ');
        }

        return entries.ToString();
    }
}
