// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.ImageFiles;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random bytes and damaged PNG, GIF, BMP and TIFF files decode or are refused with the documented exceptions.</summary>
public sealed class ImageFileFuzzTests
{
    /// <summary>The prefix of the sample pictures' resource names.</summary>
    private const string ResourcePrefix = "HyperPdfLibrary.Tests.ImageFiles.";

    /// <summary>The weight of damaged real files against random bytes.</summary>
    private const int DamagedWeight = 4;

    /// <summary>Gets damaged copies of every sample picture.</summary>
    private static Gen<byte[]> DamagedFiles { get; } = Gen.OneOf([.. SampleFiles().Select(FuzzInputs.Damaged)]);

    /// <summary>Random bytes and damaged pictures decode, or fail with <see cref="NotSupportedException"/> or <see cref="InvalidDataException"/>.</summary>
    [Test]
    public void ImageFilesDecodeOrAreRefused() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, DamagedFiles)).Sample(static file =>
        {
            using var budget = FuzzInputs.Budget();
            try
            {
                var image = PdfImageFiles.Decode(file, budget.Token);
                if (image.Width <= 0 || image.Height <= 0)
                {
                    throw new InvalidOperationException($"A picture decoded at {image.Width} by {image.Height}.");
                }
            }
            catch (NotSupportedException)
            {
                // The documented refusal of a format this reader does not take.
            }
            catch (InvalidDataException)
            {
                // The documented refusal of a damaged file.
            }
        });

    /// <summary>Format detection takes any bytes without throwing.</summary>
    [Test]
    public void FormatDetectionTakesAnyBytes() => Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, DamagedFiles)).Sample(static file => _ = PdfImageFiles.Detect(file));

    /// <summary>Reads every sample picture embedded in the test assembly.</summary>
    /// <returns>The files.</returns>
    private static List<byte[]> SampleFiles()
    {
        var assembly = typeof(ImageFileFuzzTests).Assembly;
        var files = new List<byte[]>();
        foreach (var name in assembly.GetManifestResourceNames().Where(static name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            files.Add(copy.ToArray());
        }

        return files;
    }
}
