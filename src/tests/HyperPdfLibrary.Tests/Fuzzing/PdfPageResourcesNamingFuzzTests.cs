// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the names given to a page's resources against a simple model.</summary>
public sealed class PdfPageResourcesNamingFuzzTests
{
    /// <summary>The number of generated pages.</summary>
    private const int Samples = 200;

    /// <summary>The number of resource categories.</summary>
    private const int Categories = 8;

    /// <summary>The most resources added to a page, enough to pass the cached names in one category.</summary>
    private const int MostAdds = 400;

    /// <summary>The number of different objects added.</summary>
    private const int Objects = 90;

    /// <summary>The resource categories.</summary>
    private enum ResourceKind
    {
        /// <summary>A font dictionary.</summary>
        Font = 0,

        /// <summary>An image object.</summary>
        Image = 1,

        /// <summary>A form object.</summary>
        Form = 2,

        /// <summary>A shading dictionary.</summary>
        Shading = 3,

        /// <summary>A tiling or shading pattern.</summary>
        Pattern = 4,

        /// <summary>A graphics state.</summary>
        State = 5,

        /// <summary>A colour space array.</summary>
        ColorSpace = 6,

        /// <summary>A marked content property list.</summary>
        Properties = 7,
    }

    /// <summary>The same object keeps its name, different objects get different ones, and clearing starts the numbering again.</summary>
    [Test]
    public void NamesAreStableAndUnique()
    {
        var category = Gen.Frequency((Categories, Gen.Enum<ResourceKind>()), (Categories * Categories, Gen.Const(ResourceKind.Font)));
        var add = Gen.Select(category, Gen.Int[1, Objects], static (kind, number) => new Added(kind, number));
        add.Array[0, MostAdds].Sample(Matches, iter: Samples);
    }

    /// <summary>Adds the resources twice, clearing between.</summary>
    /// <param name="adds">The resources.</param>
    /// <returns><see langword="true"/> when the names match the model both times.</returns>
    private static bool Matches(Added[] adds)
    {
        var sink = new ListSink();
        var resources = new PdfPageResources(sink);
        _ = resources.ToDictionary();
        var first = Names(resources, adds);
        var listed = resources.ToDictionary().Count;
        var empty = resources.IsEmpty;
        resources.Clear();
        var second = Names(resources, adds);

        // Images and forms are both listed under /XObject.
        var groups = adds.Select(static added => added.Category == ResourceKind.Form ? ResourceKind.Image : added.Category).Distinct().Count();
        return first.SequenceEqual(second)
            && first.Distinct(StringComparer.Ordinal).Count() == adds.Distinct().Count()
            && listed == groups
            && empty == (adds.Length == 0);
    }

    /// <summary>Adds each resource and collects the name it gets.</summary>
    /// <param name="resources">The page's resources.</param>
    /// <param name="adds">The resources.</param>
    /// <returns>The names with their category.</returns>
    private static List<string> Names(PdfPageResources resources, Added[] adds) =>
        [.. adds.Select(added => $"{added.Category}:{Name(resources, added).Value}")];

    /// <summary>Adds one resource.</summary>
    /// <param name="resources">The page's resources.</param>
    /// <param name="added">The resource.</param>
    /// <returns>Its name.</returns>
    private static PdfResourceName Name(PdfPageResources resources, Added added)
    {
        var id = new PdfObjectId(added.Number, 0);
        return added.Category switch
        {
            ResourceKind.Font => resources.AddFont(id),
            ResourceKind.Image => resources.AddImage(id),
            ResourceKind.Form => resources.AddForm(id),
            ResourceKind.Shading => resources.AddShading(id),
            ResourceKind.Pattern => resources.AddPattern(id),
            ResourceKind.State => resources.AddGraphicsState(id),
            ResourceKind.ColorSpace => resources.AddColorSpace(id),
            _ => resources.AddProperties(id),
        };
    }

    /// <summary>One resource to add.</summary>
    /// <param name="Category">Its category.</param>
    /// <param name="Number">Its object number.</param>
    private sealed record Added(ResourceKind Category, int Number);
}
