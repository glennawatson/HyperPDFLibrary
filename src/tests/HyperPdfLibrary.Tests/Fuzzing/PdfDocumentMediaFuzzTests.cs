// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks optional annotation state and both embedded and external media clips.</summary>
public sealed class PdfDocumentMediaFuzzTests
{
    /// <summary>Movie options have defaults when no activation dictionary is given, while a sound annotation needs a stream.</summary>
    [Test]
    public void MovieAndSoundEntriesUseTheirOwnOptions() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (active, present, poster) =>
        {
            var action = active ? "/A << /Start 7 /Duration (9) /ShowControls true >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Annots [0 4 0 R 5 0 R << /Subtype /Screen >>]",
                $"<< /Subtype /Movie /Rect [0 0 2 2] /Movie << /F (film) /Poster {(poster ? "true" : "false")} >> {action} >>",
                $"<< /Subtype /Sound {(present ? "/Sound 6 0 R" : string.Empty)} >>",
                MiniPdf.Stream("/R 22050", "samples"));
            var entries = PdfDocumentMedia.GetMultimediaAnnotations(doc);
            var movie = entries[0].Movie!;
            return movie.HasPoster == poster && movie.Activation.Start == (active ? "7" : null) && movie.Activation.ShowControls == active && movie.Activation.Mode == "Once"
                && (entries[1].Sound?.Encoding == "Raw") == present && entries[^1].Screen?.Action is null
                && entries.Length == PdfDocumentMedia.GetMultimediaAnnotations(doc, PdfDocumentPages.GetPage(doc, 0)).Length;
        });

    /// <summary>Clip sections resolve to the embedded-file stream or an external filename, and a cyclic section chain is bounded.</summary>
    [Test]
    public void ClipSectionsResolveTheirActualData() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick("UF", "F", "external", "stream")), Gen.Const(shape.Flag()))).Sample(static (storage, cycle) =>
        {
            var data = storage switch
            {
                "external" => "(track)",
                "stream" => "6 0 R",
                _ => $"<< /F (track) /EF << /{storage} 6 0 R >> >>",
            };
            using var doc = StructureDocuments.Open(
                string.Empty,
                $"<< /S /MCS /D {(cycle ? "4 0 R" : "5 0 R")} >>",
                $"<< /N (audio) /D {data} /P << /TF (TEMPALWAYS) >> >>",
                MiniPdf.Stream(string.Empty, "audio"));
            const int section = 4;
            var clip = PdfDocumentMedia.ReadMediaClip(doc, StoreReading.GetDictionary(doc.Objects, new(section, 0))!, 0);
            if (cycle)
            {
                while (clip.Section is { } more)
                {
                    clip = more;
                }

                return clip.Subtype == "MCS" && clip.Data is null;
            }

            var resolved = clip.Section!;
            return resolved.Subtype == "MCD" && resolved.Permission == "TEMPALWAYS" && resolved.FileName == (storage == "stream" ? null : "track")
                && (resolved.Data is not null) == (storage != "external");
        });
}
