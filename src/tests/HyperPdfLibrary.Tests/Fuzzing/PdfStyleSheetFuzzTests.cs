// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named style lookup and how cached results respond to a change higher in the hierarchy.</summary>
public sealed class PdfStyleSheetFuzzTests
{
    /// <summary>Replacing an existing style updates its descendants, but does not add another style or lose direct formatting.</summary>
    [Test]
    public void ReplacingBaseStyleRefreshesDescendants()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var family = new PdfFontFamily(creator.AddBuiltInFont(AppearanceFont.Helvetica));
        Gen.Select(Gen.Byte, Gen.Bool).Sample((value, bold) =>
        {
            const string Child = "Subheading";
            var size = value + 1;
            var sheet = PdfStyleSheet.CreateDefault(family, size);
            var before = sheet.Count;
            var derived = new PdfStyle(Child) { BasedOn = PdfStyleNames.Normal, Character = new() { Bold = bold } };
            sheet.Add(derived);
            var original = sheet.Resolve(Child);
            var normal = sheet.Get(PdfStyleNames.Normal)!;
            sheet.Add(normal with { Character = normal.Character! with { Size = size + 1 } });
            var replacement = sheet.Resolve(Child);
            return sheet.Count == before + 1 && sheet.Contains(Child) && sheet.Find(Child) == Child && ReferenceEquals(sheet.Get(Child), derived)
                && MathF.Abs(original.Character.Size - size) < float.Epsilon && MathF.Abs(replacement.Character.Size - (size + 1)) < float.Epsilon
                && replacement.Character.Bold == bold && ReferenceEquals(replacement.Character.Family, family) && sheet.Get("absent") is null && sheet.Find("absent") is null;
        });
    }
}
