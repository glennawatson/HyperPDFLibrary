// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the refusals of edits and the detection of linearization.</summary>
public sealed class PdfDocumentEditGuardFuzzTests
{
    /// <summary>The first value neither flatten enumeration defines.</summary>
    private const int Undefined = 8;

    /// <summary>The label of an open edit.</summary>
    private const string Label = "open edit";

    /// <summary>The most pages listed for flattening.</summary>
    private const int MostListed = 4;

    /// <summary>The longest random word.</summary>
    private const int LongestWord = 8;

    /// <summary>The number of files tried.</summary>
    private const int Samples = 100;

    /// <summary>A one page file.</summary>
    private static readonly string[] OnePage =
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
    ];

    /// <summary>A first object that is not a dictionary, mentioning linearization.</summary>
    private static readonly Gen<string> NotDictionaries = Gen.OneOf(
        Gen.Const("[/Linearized]"),
        Gen.Const(">> /Linearized"),
        Gen.Int.Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} /Linearized")),
        Gen.Char['a', 'z'].Array[1, LongestWord].Select(static letters => $"(/Linearized {new string(letters)})"),
        Gen.Char['a', 'z'].Array[1, LongestWord].Select(static letters => $"/Linearized{new string(letters)}"));

    /// <summary>
    /// Flattening refuses an undefined option and a signed file, and a list of pages with nothing to flatten changes none,
    /// however the list repeats them.
    /// </summary>
    [Test]
    public void FlatteningRefusesWhatItCannotDo() =>
        Gen.Select(Gen.Bool, Gen.Int[Undefined, int.MaxValue], Gen.Int[0, 0].Array[1, MostListed], Gen.Bool).Sample(
            static (targets, undefined, pages, signed) =>
            {
                var objects = signed ? ["<< /Type /Catalog /Pages 2 0 R /Perms << >> >>", .. OnePage[1..]] : OnePage;
                using var document = PdfDocumentReader.Open(MiniPdf.Build(objects), null);
                var options = targets ? new PdfFlattenOptions { Targets = (PdfFlattenTargets)undefined } : new PdfFlattenOptions { Mode = (PdfFlattenMode)undefined };
                return signed
                    ? PdfDocumentFlattening.GetRefusal(document) == PdfFlattenRefusal.Signed
                        && Throws<InvalidOperationException>(() => PdfDocumentFlattening.Flatten(document, pages, new PdfFlattenOptions()))
                    : Throws<ArgumentOutOfRangeException>(() => PdfDocumentFlattening.Flatten(document, pages, options))
                        && PdfDocumentFlattening.Flatten(document, pages, new PdfFlattenOptions()).PagesChanged == 0;
            },
            iter: Samples);

    /// <summary>An edit from another thread cannot join an open one; undone work can be redone.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task AnOpenEditBelongsToItsThread(CancellationToken cancellationToken) =>
        Gen.Int.SampleAsync(
            async value =>
            {
                using var document = PdfDocumentReader.Open(MiniPdf.Build(OnePage), null);
                var open = PdfDocumentEditing.BeginEdit(document, Label);
                Task<bool> other;
                try
                {
                    other = Task.Factory.StartNew(
                        static state => Throws<InvalidOperationException>(() => Edit((PdfDocument)state!, 0)),
                        document,
                        cancellationToken,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);
                    if (!await other)
                    {
                        return false;
                    }
                }
                finally
                {
                    open.Dispose();
                }

                Edit(document, value);
                var changed = document.Catalog.GetInt32(KnownName.Count);
                var undone = PdfDocumentEditing.Undo(document);
                var redone = PdfDocumentEditing.Redo(document);
                return changed == value && undone && redone && document.Catalog.GetInt32(KnownName.Count) == value;
            },
            iter: Samples,
            threads: 1);

    /// <summary>A file whose first object is not a dictionary has no linearization, whatever that object mentions.</summary>
    [Test]
    public void OnlyADictionaryDeclaresLinearization() =>
        NotDictionaries.Sample(
            static first =>
            {
                var bytes = FirstObjectIsNotADictionary(first);
                using var document = PdfDocumentReader.Open(bytes, null);
                return PdfDocumentLinearization.GetInfo(document) is null && !PdfDocumentLinearization.IsDeclared(document);
            },
            iter: Samples);

    /// <summary>Builds a file whose first object in the file is one that nothing refers to.</summary>
    /// <param name="first">The body of that object.</param>
    /// <returns>The file.</returns>
    private static byte[] FirstObjectIsNotADictionary(string first)
    {
        string[] bodies = [first, .. OnePage];
        int[] numbers = [bodies.Length, 1, 2, 3];
        var output = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[bodies.Length + 1];
        for (var i = 0; i < bodies.Length; i++)
        {
            offsets[numbers[i]] = output.Length;
            _ = output.Append(CultureInfo.InvariantCulture, $"{numbers[i]} 0 obj\n{bodies[i]}\nendobj\n");
        }

        var table = output.Length;
        _ = output.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
        foreach (var offset in offsets.AsSpan(1))
        {
            _ = output.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        _ = output.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(output.ToString());
    }

    /// <summary>Records a number on the catalog as an edit.</summary>
    /// <param name="document">The document.</param>
    /// <param name="value">The number.</param>
    private static void Edit(PdfDocument document, int value) =>
        PdfDocumentEditing.RunObjectEdit(
            document,
            "count",
            PdfChangeKinds.Other,
            "count",
            value,
            (edits, number) =>
            {
                var catalog = document.Catalog.Clone();
                catalog.Set(KnownName.Count, PdfValue.FromInteger(number));
                PdfPageTreeWriter.ReplaceCatalog(edits.Transaction, document.Objects, catalog);
            });

    /// <summary>Determines whether an action throws.</summary>
    /// <typeparam name="T">The exception expected.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool Throws<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (T)
        {
            return true;
        }
    }
}
