// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks expansion of inline image keys, filter chains and colour spaces for an image XObject.</summary>
public sealed class InlineImageDictionaryFuzzTests
{
    /// <summary>Only Indexed arrays resolve their second element as a colour space. Separation arrays keep a colorant name there.</summary>
    [Test]
    public void ColorantNamesAreNotColorSpaceResources() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (number, abbreviated) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var resource = $"Ink{number}";
            var named = store.Names.Intern(resource);
            var spaces = new PdfDictionary(store);
            spaces.Set(named, PdfValue.FromName(KnownName.DeviceCMYK));
            var page = new PdfDictionary(store);
            page.Set(KnownName.ColorSpace, PdfValue.FromDictionary(spaces));
            var resources = new PageResourceEdit(store, page);
            var dictionary = Make($"/CS [/{(abbreviated ? "I" : "Indexed")} /{resource} 0 <00000000>]");
            var expanded = dictionary!.GetArray(KnownName.ColorSpace)!;
            var separation = Make($"/CS [/Separation /{resource} /DeviceGray << >>]")!.GetArray(KnownName.ColorSpace)!;
            return expanded.GetName(0).Is(KnownName.Indexed) && expanded.GetName(1).Is(KnownName.DeviceCMYK) && separation.GetName(1) == named
                && Make("/CS [/I /Undefined 0 <>]") is null && Make("/CS /Undefined") is null
                && Make("/CS /G")!.IsName(KnownName.ColorSpace, KnownName.DeviceGray) && Make("/CS /DeviceRGB")!.IsName(KnownName.ColorSpace, KnownName.DeviceRGB)
                && Make($"/CS /{resource}")!.IsName(KnownName.ColorSpace, KnownName.DeviceCMYK) && Make("/CS [/I [/CalGray << >>] 0 <>]") is not null;

            PdfDictionary? Make(string entries) => InlineImageDictionary.Build(store, Encoding.ASCII.GetBytes(entries), resources);
        });

    /// <summary>Abbreviated keys win over full keys, and expanding filters leaves the chain's order unchanged.</summary>
    [Test]
    public void KeysAndFiltersExpandIndependently() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (width, shortFirst) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var widths = shortFirst ? $"/W {width} /Width 0" : $"/Width 0 /W {width}";
            var resources = new PageResourceEdit(store, null);
            var text = $"{widths} /L 100 /I true /F [/A85 /DCT /JPXDecode] /CS 0";
            var dictionary = InlineImageDictionary.Build(store, Encoding.ASCII.GetBytes(text), resources)!;
            var filters = dictionary.GetArray(KnownName.Filter)!;
            return dictionary.GetInteger(KnownName.Width) == width && dictionary.GetBoolean(KnownName.Interpolate)
                && !dictionary.ContainsKey(store.Names.Intern("L")) && dictionary.IsName(KnownName.Type, KnownName.XObject) && dictionary.IsName(KnownName.Subtype, KnownName.Image)
                && filters.GetName(0).Is(KnownName.ASCII85Decode) && filters.GetName(1).Is(KnownName.DCTDecode) && filters.Items[^1].AsName().Is(KnownName.JPXDecode)
                && InlineImageDictionary.Build(store, "/F /Fl"u8, resources)!.IsName(KnownName.Filter, KnownName.FlateDecode);
        });
}
