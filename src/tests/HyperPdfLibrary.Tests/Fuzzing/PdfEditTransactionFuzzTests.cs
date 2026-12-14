// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks a transaction's trailer changes and its refusal to work after it has ended.</summary>
public sealed class PdfEditTransactionFuzzTests
{
    /// <summary>The distinct trailer keys a generated history writes to; few keys make repeated writes common.</summary>
    private const int Keys = 3;

    /// <summary>The number of ways an ended transaction is used again.</summary>
    private const int EndedUses = 4;

    /// <summary>The most writes made by one transaction.</summary>
    private const int Writes = 12;

    /// <summary>Writing a trailer key more than once keeps the value it had before the first write, so a rollback or an undo restores it.</summary>
    [Test]
    public void RepeatedTrailerWritesKeepTheFirstValue() =>
        Gen.Select(Gen.Select(Gen.Int[0, Keys - 1], Gen.Int[0, 100]).Array[1, Writes], Gen.Bool).Sample(static (writes, commit) =>
        {
            using var document = FormDesignDocuments.OpenPlain(1);
            var trailer = document.Objects.Trailer;
            var keys = new[] { document.Objects.Names.Intern("First"u8), document.Objects.Names.Intern("Second"u8), document.Objects.Names.Intern("Third"u8) };
            var transaction = PdfDocumentEditing.BeginEdit(document, "Set trailer");
            var last = new int?[Keys];
            foreach (var (key, value) in writes)
            {
                transaction.SetTrailerEntry(keys[key], PdfValue.FromInteger(value));
                last[key] = value;
            }

            if (!transaction.IsOpen)
            {
                return false;
            }

            if (commit)
            {
                transaction.Commit();
                var committed = Matches(trailer, keys, last);
                _ = PdfDocumentEditing.Undo(document);
                return !transaction.IsOpen && committed && Matches(trailer, keys, new int?[Keys]);
            }

            transaction.Rollback();
            return !transaction.IsOpen && Matches(trailer, keys, new int?[Keys]);
        });

    /// <summary>An ended transaction refuses every change and can be disposed again without effect.</summary>
    [Test]
    public void EndedTransactionRefusesFurtherUse() =>
        Gen.Select(Gen.Bool, Gen.Int[0, EndedUses - 1]).Sample(static (commit, use) =>
        {
            using var document = FormDesignDocuments.OpenPlain(1);
            var transaction = PdfDocumentEditing.BeginEdit(document, "Ended");
            if (commit)
            {
                transaction.Commit();
            }
            else
            {
                transaction.Rollback();
            }

            transaction.Dispose();
            try
            {
                Use(transaction, use);
                return false;
            }
            catch (InvalidOperationException)
            {
                return !transaction.IsOpen;
            }
        });

    /// <summary>Uses an ended transaction one way.</summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="use">The way to use it.</param>
    private static void Use(PdfEditTransaction transaction, int use)
    {
        Action[] uses =
        [
            transaction.Commit,
            transaction.Rollback,
            () => _ = transaction.Add(PdfValue.FromInteger(1)),
            () => transaction.Delete(new(1, 0)),
        ];
        uses[use]();
    }

    /// <summary>Compares the trailer with the values expected for the keys.</summary>
    /// <param name="trailer">The live trailer.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="expected">The value of each key, or <see langword="null"/> when it is absent.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    private static bool Matches(PdfDictionary trailer, PdfName[] keys, int?[] expected)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            var value = trailer.Get(keys[i]);
            if (expected[i] is { } number ? value.AsInt32() != number : !value.IsNull)
            {
                return false;
            }
        }

        return true;
    }
}
