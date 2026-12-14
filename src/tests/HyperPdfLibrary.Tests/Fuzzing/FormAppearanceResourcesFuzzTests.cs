// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that an appearance contains just the resources its content uses.</summary>
public sealed class FormAppearanceResourcesFuzzTests
{
    /// <summary>Single and multiple fonts and optional icons work with or without a document cache.</summary>
    [Test]
    public void ResourceEntriesMatchTheRequestedFontsAndIcon() =>
        Gen.Select(Gen.Bool, Gen.Byte, Gen.Bool).Sample(static (cached, width, withIcon) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            var context = new AppearanceContext(store, new(store), new(store), default, default, null, null) { Fonts = cached ? new PdfFontCache(null) : null };
            var frame = new FormFrame(width + 1, 1, 0, default);
            var first = FormFont.CreateFallback(store, context.Fonts);
            var second = FormFont.CreateStandard(store, StandardFont.Courier, "Second", context.Fonts);
            var icon = withIcon ? PdfValue.FromStream(new(new(store), [])) : default;
            var builder = default(PdfContentBuilder);
            try
            {
                foreach (var selected in new[] { null, first })
                {
                    var form = FormAppearanceResources.Finish(ref builder, context, frame, selected, icon);
                    var resources = form.Dictionary.GetDictionary(KnownName.Resources);
                    var actualIcon = resources?.GetDictionary(KnownName.XObject)?.Get(store.Names.Intern(FormAppearanceResources.IconName)).AsStream();
                    if (!ReferenceEquals(actualIcon, icon.AsStream()) || (resources?.GetDictionary(KnownName.Font)?.ContainsKey(first.Key) == true) != (selected is not null))
                    {
                        return false;
                    }
                }

                foreach (var fonts in new FormFont[][] { [], [first], [first, second] })
                {
                    var form = FormAppearanceResources.Finish(ref builder, context, frame, fonts);
                    var table = form.Dictionary.GetDictionary(KnownName.Resources)?.GetDictionary(KnownName.Font);
                    if ((table?.Count ?? 0) != fonts.Length || Array.Exists(fonts, font => !table!.ContainsKey(font.Key)))
                    {
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                builder.Dispose();
            }
        });
}
