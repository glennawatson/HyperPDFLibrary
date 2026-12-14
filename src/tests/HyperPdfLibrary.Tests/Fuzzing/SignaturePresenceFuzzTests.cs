// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks whether signature inspection and removal agree on values in a field hierarchy.</summary>
public sealed class SignaturePresenceFuzzTests
{
    /// <summary>A field inherits its parent's type unless it supplies its own. Removal does not clear values on other fields.</summary>
    [Test]
    public void InheritedAndExplicitFieldTypesAgreeAcrossOperations() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(0, 1, PdfLimits.MaxNesting, PdfLimits.MaxNesting + 1)).Sample(static (parentSig, overrideType, filled, perms, depth) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var store = document.Objects;
            var signatureType = parentSig != overrideType;
            var leaf = new PdfDictionary(store);
            leaf.Set(KnownName.T, PdfValue.FromString("Field"u8.ToArray()));
            if (overrideType || depth == 0)
            {
                leaf.Set(KnownName.FT, PdfValue.FromName(signatureType ? KnownName.Sig : KnownName.Tx));
            }

            if (filled)
            {
                leaf.Set(KnownName.V, PdfValue.FromDictionary(new(store)));
            }

            var leafId = StoreEditing.Add(store, PdfValue.FromDictionary(leaf));
            var id = leafId;
            for (var level = 0; level < depth; level++)
            {
                var parent = new PdfDictionary(store);
                if (level == depth - 1)
                {
                    parent.Set(KnownName.FT, PdfValue.FromName(parentSig ? KnownName.Sig : KnownName.Tx));
                }

                parent.Set(KnownName.Kids, PdfValue.FromArray(new(store, [PdfValue.FromReference(id)])));
                id = StoreEditing.Add(store, PdfValue.FromDictionary(parent));
            }

            var form = new PdfDictionary(store);
            form.Set(KnownName.Fields, PdfValue.FromArray(new(store, [PdfValue.Null, PdfValue.FromReference(id)])));
            store.Catalog.Set(KnownName.AcroForm, PdfValue.FromDictionary(form));
            if (perms)
            {
                store.Catalog.Set(KnownName.Perms, PdfValue.FromDictionary(new(store)));
            }

            var signed = filled && depth <= PdfLimits.MaxNesting && signatureType;
            var before = SignaturePresence.HasSignature(store);
            var removed = PdfDocumentSignatureEditing.RemoveSignatures(document);
            return before == (signed || perms) && removed == (signed ? 1 : 0) + (perms ? 1 : 0)
                && StoreReading.GetDictionary(store, leafId)!.ContainsKey(KnownName.V) == (filled && !signed)
                && !SignaturePresence.HasSignature(store) && PdfDocumentSignatureEditing.RemoveSignatures(document) == 0;
        });
}
