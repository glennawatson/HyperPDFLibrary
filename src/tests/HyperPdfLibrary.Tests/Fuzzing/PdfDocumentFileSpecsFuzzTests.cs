// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks relative URI resolution and the path and file system selected by launch actions.</summary>
public sealed class PdfDocumentFileSpecsFuzzTests
{
    /// <summary>Number of documents per generated action.</summary>
    private const int Samples = 32;

    /// <summary>PDF drive syntax applies to a single drive letter only. UNC and relative paths keep their components.</summary>
    [Test]
    public void WindowsAndPosixPathsPreserveComponents() =>
        Gen.Byte.Sample(static seed =>
        {
            var leaf = string.Create(CultureInfo.InvariantCulture, $"doc{seed}.pdf");
            string[] paths = [string.Empty, "/", "/a", $"//host/share/{leaf}", $"/b/{leaf}", $"/1/{leaf}", $"dir/{leaf}", $"/pages/{leaf}"];
            foreach (var path in paths)
            {
                var expected = path.StartsWith("/b/", StringComparison.Ordinal) ? $"b:\\{leaf}" : path.Replace('/', '\\');
                if (PdfDocumentFileSpecs.ToPlatformPath(path, true) != expected || PdfDocumentFileSpecs.ToPlatformPath(path, false) != path)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A relative link replaces the base's last path segment; a colon in a query or subdirectory is not a scheme.</summary>
    [Test]
    public void RelativeUrisResolveAgainstTheCatalog() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (baseDefined, suffix) =>
            {
                const string address = "https://example.test/base/index.pdf";
                using var doc = StructureDocuments.Open(baseDefined ? $"/URI << /Base ({address}) >>" : string.Empty);
                var query = string.Create(CultureInfo.InvariantCulture, $"docs/x:{suffix}?q=a:b");
                string[] paths = [query, "../up", "/root", "#page", "mailto:user@example.test", "//[invalid"];
                var action = new PdfDictionary(doc.Objects);
                foreach (var path in paths)
                {
                    action.Set(KnownName.URI, PdfValue.FromString(Encoding.UTF8.GetBytes(path)));
                    var resolved = PdfDocumentFileSpecs.ReadUri(doc, action);
                    var expected = path;
                    if (baseDefined)
                    {
                        expected = Uri.TryCreate(new(address), path, out var result) ? result.AbsoluteUri : address + path;
                    }

                    if (resolved.Uri != expected)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>The portable file specification takes precedence over the Windows fallback; a URL is not converted into a platform path.</summary>
    [Test]
    public void LaunchUsesTheFirstAvailableFileSpec() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (primary, windows, url, suffix) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var name = string.Create(CultureInfo.InvariantCulture, $"folder/doc{suffix}");
                var spec = new PdfDictionary(doc.Objects);
                spec.Set(KnownName.F, PdfValue.FromString(Encoding.ASCII.GetBytes(name)));
                if (url)
                {
                    spec.Set(doc.Objects.Names.Intern("FS"u8), PdfValue.FromName(doc.Objects.Names.Intern("URL"u8)));
                }

                var win = new PdfDictionary(doc.Objects);
                var action = new PdfDictionary(doc.Objects);
                if (windows)
                {
                    win.Set(KnownName.F, PdfValue.FromDictionary(spec));
                    action.Set(KnownName.Win, PdfValue.FromDictionary(win));
                }

                if (primary)
                {
                    action.Set(KnownName.F, PdfValue.FromDictionary(spec));
                }

                var selected = PdfDocumentFileSpecs.ReadLaunch(doc, action);
                if (!primary && !windows)
                {
                    return !selected.HasAction;
                }

                return url
                    ? selected.Value is UriAction link && link.Uri == name
                    : selected.Value is LaunchAction launch && launch.File == name.Replace('/', Path.DirectorySeparatorChar);
            },
            iter: Samples);
}
