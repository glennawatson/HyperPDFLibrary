// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field attribute inheritance, text encodings and button state selection.</summary>
public sealed class FieldAttributesFuzzTests
{
    /// <summary>A cyclic chain with no value stops at the same limit as a long chain without that value.</summary>
    [Test]
    public void EmptyAndCyclicParentsHaveNoInheritedValue() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (cycle, suffix) =>
        {
            var parent = new PdfDictionary(null);
            var child = new PdfDictionary(null);
            parent.Set(KnownName.T, PdfValue.FromString([0xfe, 0xff]));
            child.Set(KnownName.Parent, PdfValue.FromDictionary(parent));
            if (cycle)
            {
                parent.Set(KnownName.Parent, PdfValue.FromDictionary(child));
            }

            if (!FieldAttributes.Find(child, KnownName.V).IsNull || FieldAttributes.HasName(child) || FieldAttributes.GetFullName(child).Length != 0)
            {
                return false;
            }

            var name = suffix.ToString(CultureInfo.InvariantCulture);
            var value = PdfValue.FromString(Encoding.ASCII.GetBytes(name));
            parent.Set(KnownName.Parent, default);
            parent.Set(KnownName.T, value);
            child.Set(KnownName.T, value);
            return FieldAttributes.HasName(child) && FieldAttributes.GetFullName(child) == $"{name}.{name}";
        });

    /// <summary>Normal appearance keys are compared by their spelling, not their insertion order or assigned name number.</summary>
    [Test]
    public void WidgetStatesUseTheFirstNonOffSpelling() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (reverse, suffix) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            var widget = new PdfDictionary(store);
            var appearance = new PdfDictionary(store);
            var normal = new PdfDictionary(store);
            if (FieldAttributes.GetOnState(widget, store.Names).Length != 0)
            {
                return false;
            }

            widget.Set(KnownName.AP, PdfValue.FromDictionary(appearance));
            if (!FieldAttributes.GetOnStateName(widget, store.Names).IsNone)
            {
                return false;
            }

            appearance.Set(KnownName.N, PdfValue.FromDictionary(normal));
            normal.Set(store.Names.Intern("Off"u8), PdfValue.FromInteger(1));
            var text = suffix.ToString(CultureInfo.InvariantCulture);
            var bytes = Encoding.ASCII.GetBytes(text);
            var first = $"A{text}";
            var last = $"Z{text}";
            foreach (var spelling in reverse ? new[] { last, first } : new[] { first, last })
            {
                normal.Set(store.Names.Intern(Encoding.ASCII.GetBytes(spelling)), PdfValue.FromInteger(1));
            }

            var literal = PdfValue.FromString(bytes);
            return FieldAttributes.GetOnState(widget, store.Names) == first
                && FieldAttributes.ReadText(literal) == text
                && FieldAttributes.ReadText(PdfValue.FromStream(new(new(store), bytes))) == text
                && FieldAttributes.ReadText(default).Length == 0
                && FieldAttributes.ReadState(literal, store.Names) == text
                && FieldAttributes.ReadState(PdfValue.FromName(store.Names.Intern(bytes)), store.Names) == text
                && FieldAttributes.ReadState(default, store.Names).Length == 0;
        });
}
