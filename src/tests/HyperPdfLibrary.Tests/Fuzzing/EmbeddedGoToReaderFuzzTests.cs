// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks embedded-document destinations and bounded paths without opening any target file.</summary>
public sealed class EmbeddedGoToReaderFuzzTests
{
    /// <summary>A nested target is a sequence of steps. A missing step, a loop and a chain past the depth limit are distinct.</summary>
    [Test]
    public void ReadsTargetPathWithoutFollowingLoops() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (extra, loop, deep) =>
        {
            using var doc = StructureDocuments.Open("/OpenAction << /S /GoToE /F << /FS /URL /F (https://example.test/file.pdf) >> /D /chapter /NewWindow true >>");
            var store = doc.Objects;
            var action = doc.Catalog.GetDictionary(KnownName.OpenAction)!;
            var empty = EmbeddedGoToReader.Read(doc, action);
            var step = new PdfDictionary(store);
            action.Set(KnownName.T, PdfValue.FromDictionary(step));
            step.Set(KnownName.P, PdfValue.FromInteger(extra));
            step.Set(KnownName.A, PdfValue.FromString("clip"u8.ToArray()));
            step.Set(KnownName.N, PdfValue.FromString("map.pdf"u8.ToArray()));
            step.Set(KnownName.R, PdfValue.FromName(store.Names.Intern("C")));
            var before = EmbeddedGoToReader.Read(doc, action);
            var tail = step;
            var count = deep ? PdfLimits.MaxNesting : 1;
            for (var i = 0; i < count; i++)
            {
                var next = new PdfDictionary(store);
                next.Set(KnownName.P, PdfValue.FromString("page"u8.ToArray()));
                next.Set(KnownName.A, PdfValue.FromInteger(i));
                tail.Set(KnownName.T, PdfValue.FromDictionary(next));
                tail = next;
            }

            if (loop)
            {
                tail.Set(KnownName.T, PdfValue.FromDictionary(step));
            }

            var result = EmbeddedGoToReader.Read(doc, action);
            return empty is { Targets.Length: 0, EmbeddedFile: null, File: "https://example.test/file.pdf", NamedDestination: "chapter", NewWindow: true }
                && before.Targets is [{ Relationship: "C", FileName: "map.pdf", AttachmentName: "clip" }] && before.Targets[0].AttachmentPage == extra
                && result.Targets.Length == Math.Min(count + 1, PdfLimits.MaxNesting) && result.Targets[1] is { AttachmentIndex: 0, AttachmentPageDestination: "page" }
                && result.HasTargetLoop == (deep || loop);
        });

    /// <summary>A remote explicit destination uses a zero-based page number, not an object in the source file.</summary>
    [Test]
    public void ExplicitAndNamedDestinationsAreNotConfused() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (explicitPage, localFile) =>
        {
            var file = localFile ? "/F (manual.pdf)" : string.Empty;
            using var doc = StructureDocuments.Open($"/OpenAction << /S /GoToE /D {(explicitPage ? "[1 /Fit]" : "(chapter)")} {file} >>");
            var action = (EmbeddedGoToAction)PdfDocumentActions.GetOpenAction(doc)!.Action.Value!;
            return action.File == (localFile ? "manual.pdf" : null) && action.Destination?.PageIndex == (explicitPage ? 1 : null)
                && action.NamedDestination == (explicitPage ? null : "chapter") && action.NewWindow is null;
        });
}
