// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Removes widgets from field trees of every shape.</summary>
public sealed class PdfFieldRemovalFuzzTests
{
    /// <summary>The number of generated forms.</summary>
    private const int Samples = 20_000;

    /// <summary>The number of field objects.</summary>
    private const int Fields = 5;

    /// <summary>The kids a field may choose: later fields, then other things.</summary>
    private const int Choices = 10;

    /// <summary>The object number of the first field.</summary>
    private const int FirstField = 6;

    /// <summary>A chain deeper than the walk follows.</summary>
    private const int TooDeep = 70;

    /// <summary>The number of depths tried.</summary>
    private const int DeepSamples = 200;

    /// <summary>How the form is written.</summary>
    private enum Form
    {
        /// <summary>The catalog has no form.</summary>
        Missing = 0,

        /// <summary>The form is its own object.</summary>
        Object = 1,

        /// <summary>The form is inside the catalog.</summary>
        Inline = 2,
    }

    /// <summary>Gets one field.</summary>
    private static Gen<Node> Field =>
        Gen.Select(Gen.Int[0, Choices], Gen.Int[0, Choices], Gen.Bool, Gen.Bool, Gen.Bool)
            .Select(static (first, second, named, typed, inline) => new Node(first, second, named, typed, inline));

    /// <summary>Removing widgets keeps a readable form, and counts no field twice.</summary>
    [Test]
    public void RemovingWidgetsKeepsTheFormReadable() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Field.Array[Fields],
            Gen.Int[0, (1 << Fields) - 1],
            Gen.Const(shape.Pick(Enum.GetValues<Form>())),
            Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool))).Sample(
            static (nodes, widgets, form, extras) =>
            {
                using var document = PdfDocumentReader.Open(Build(nodes, new(form, extras.Item1, extras.Item2, extras.Item3)), null);
                var removed = Remove(document, widgets);
                return removed.FieldsRemoved <= Fields && (form != Form.Missing || removed is { FieldsRemoved: 0, FormRemoved: false });
            },
            iter: Samples);

    /// <summary>A field tree is emptied from a widget as deep as the walk follows, and kept as written beyond that.</summary>
    [Test]
    public void ADeepTreeIsKept() =>
        Gen.Int[1, TooDeep].Sample(
            static depth =>
            {
                var objects = new List<string>
                {
                    "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                };
                for (var i = 0; i < depth; i++)
                {
                    // Each field holds the next object.
                    var next = objects.Count + 1;
                    next++;
                    objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /T (f) /Kids [{next} 0 R] >>"));
                }

                objects.Add("<< /Subtype /Widget >>");
                using var document = PdfDocumentReader.Open(MiniPdf.Build([.. objects]), null);
                return Remove(document, [objects.Count]).FieldsRemoved > 0 == depth <= PdfLimits.MaxNesting;
            },
            iter: DeepSamples);

    /// <summary>Removes the fields a set of widgets chooses.</summary>
    /// <param name="document">The document.</param>
    /// <param name="widgets">A bit for each field object.</param>
    /// <returns>What was removed.</returns>
    private static PdfFieldRemovalResult Remove(PdfDocument document, int widgets)
    {
        var chosen = new List<int>(Fields);
        for (var i = 0; i < Fields; i++)
        {
            if ((widgets & (1 << i)) != 0)
            {
                chosen.Add(FirstField + i);
            }
        }

        return Remove(document, chosen);
    }

    /// <summary>Removes widgets in one edit.</summary>
    /// <param name="document">The document.</param>
    /// <param name="widgets">The object numbers of the widgets.</param>
    /// <returns>What was removed.</returns>
    private static PdfFieldRemovalResult Remove(PdfDocument document, IReadOnlyList<int> widgets)
    {
        var run = new Run(document, [.. widgets]);
        PdfDocumentEditing.RunEdit(document, "Remove fields", PdfChangeKinds.FormFill, run, static (transaction, state) =>
            state.Results.Add(PdfFieldRemoval.Remove(transaction, state.Document.Objects, state.Widgets, [])));
        return run.Results[0];
    }

    /// <summary>Writes a form whose field objects point at later ones, so the tree has no cycles.</summary>
    /// <param name="nodes">The fields.</param>
    /// <param name="layout">How the form is written.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Node[] nodes, Layout layout)
    {
        var bodies = new string[nodes.Length];
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            var kids = $"{Kid(node.First, i, node.Inline)} {Kid(node.Second, i, false)}";
            var name = node.Named ? "/T (field)" : string.Empty;
            var type = node.Typed ? "/FT /Tx" : string.Empty;
            bodies[i] = $"<< {name} {type} /Kids [{kids}] >>";
        }

        var order = layout.Calculated ? "/CO [6 0 R 7 0 R << /T (direct) >>]" : string.Empty;
        var xfa = layout.Xfa ? "/XFA (packet)" : string.Empty;
        var fields = layout.Listed ? $"/Fields [6 0 R 8 0 R 3 {bodies[^1]} << /Kids [] >>]" : string.Empty;
        var form = $"<< {fields} {order} {xfa} >>";
        var entry = layout.Form switch
        {
            Form.Object => "/AcroForm 4 0 R",
            Form.Inline => $"/AcroForm {form}",
            _ => string.Empty,
        };
        return MiniPdf.Build(
        [
            $"<< /Type /Catalog /Pages 2 0 R {entry} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            form,
            "null",
            .. bodies,
        ]);
    }

    /// <summary>Writes one kid: a later field object, a direct widget or nothing.</summary>
    /// <param name="choice">Which kid.</param>
    /// <param name="index">The field holding it.</param>
    /// <param name="inline">Whether a direct kid has its own kids.</param>
    /// <returns>The kid.</returns>
    private static string Kid(int choice, int index, bool inline)
    {
        var later = index + 1 + choice;
        if (later < Fields)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{FirstField + later} 0 R");
        }

        if (inline)
        {
            return string.Create(CultureInfo.InvariantCulture, $"<< /T (inline) /Kids [{FirstField + Fields - 1} 0 R {FirstField} 0 R] >>");
        }

        return choice % Fields == 0 ? "<< /Subtype /Widget >>" : string.Empty;
    }

    /// <summary>One field.</summary>
    /// <param name="First">Its first kid.</param>
    /// <param name="Second">Its second kid.</param>
    /// <param name="Named">Whether it has a name.</param>
    /// <param name="Typed">Whether it has a type.</param>
    /// <param name="Inline">Whether a direct kid has kids.</param>
    private sealed record Node(int First, int Second, bool Named, bool Typed, bool Inline);

    /// <summary>How the form is written.</summary>
    /// <param name="Form">Where the form is.</param>
    /// <param name="Listed">Whether it has a field list.</param>
    /// <param name="Calculated">Whether it has a calculation order.</param>
    /// <param name="Xfa">Whether it has XFA data.</param>
    private sealed record Layout(Form Form, bool Listed, bool Calculated, bool Xfa);

    /// <summary>The state of one removal.</summary>
    /// <param name="Document">The document.</param>
    /// <param name="Widgets">The widgets to remove.</param>
    private sealed record Run(PdfDocument Document, HashSet<int> Widgets)
    {
        /// <summary>Gets what was removed.</summary>
        internal List<PdfFieldRemovalResult> Results { get; } = [];
    }
}
