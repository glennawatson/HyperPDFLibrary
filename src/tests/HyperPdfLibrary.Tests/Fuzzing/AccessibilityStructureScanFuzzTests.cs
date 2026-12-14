// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks table facts and namespace membership used by the accessibility tree walk.</summary>
public sealed class AccessibilityStructureScanFuzzTests
{
    /// <summary>PDF/UA accepts an empty replacement string as intentional. WTPDF requires nonempty replacement text or a nonempty alternate description.</summary>
    [Test]
    public void FigureDescriptionsRespectEachStandardsEmptyStringRule() =>
        Gen.OneOf(string.Empty, "/Alt (Picture)", "/ActualText (Photo)", "/ActualText ()", "/ActualText false").Sample(static entries =>
        {
            using var doc = StructureDocuments.Open(
                "/StructTreeRoot << /K [4 0 R 5 0 R] >>",
                $"<< /Type /StructElem /S /Figure {entries} >>",
                "<< /Type /StructElem /S /Form /K [<< /Type /OBJR /Obj 6 0 R >> << /Type /OBJR /Obj 7 0 R >>] >>",
                "<< /Subtype /Widget >>",
                "<< /Subtype /Widget >>");
            using var budget = FuzzInputs.Budget();
            var accessibility = PdfAccessibilityReader.Read(doc, budget.Token);
            var wtpdf = WtpdfScan.Check(doc, budget.Token);
            return (accessibility.GetCount(PdfAccessibilityCode.FigureNoDescription) != 0) == (entries.Length == 0)
                && Array.Exists(wtpdf.Findings, static item => item.Clause == "8.2.5.28.2") == (entries.Length == 0 || entries is "/ActualText false" or "/ActualText ()")
                && Array.Exists(wtpdf.Findings, static item => item.Clause == "8.10.1");
        });

    /// <summary>A nonstandard spelling needs a mapping unless it resolves to MathML. An unqualified standard spelling has its own remapping rule.</summary>
    [Test]
    public void UnmappedFindingsRespectTheOriginalNamespace() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (known, math, qualified, standard) =>
        {
            using var doc = StructureDocuments.Open("/StructTreeRoot << >>");
            using var budget = FuzzInputs.Budget();
            var tree = PdfStructureTree.Load(doc)!;
            var pools = doc.Objects.ScratchPools;
            var findings = AccessibilityFindingCollection.Rent(pools);
            var state = new AccessibilityStructureState(tree, null, PdfUaClaim.Part2, findings, pools, null, null, null, null, null, string.Empty, false, budget.Token);
            var dictionary = new PdfDictionary(doc.Objects);
            dictionary.Set(KnownName.S, PdfValue.FromName(dictionary.Key(standard ? "Span" : "Custom")));
            var element = new PdfStructureElement(dictionary, default, null)
            {
                Namespace = qualified ? "urn:other" : null,
                Type = known ? PdfStructureType.Paragraph : PdfStructureType.Unknown,
                ResolvesToMathMl = math,
            };
            AccessibilityStructureScan.CheckMapped(ref state, element);
            var count = findings.Counts[(int)PdfAccessibilityCode.UnmappedStructureType];
            AccessibilityFindingCollection.Release(pools, findings);
            return count == (!known && !math && (qualified || !standard) ? 1 : 0);
        });

    /// <summary>A list item needs an immediate list parent. A document parent or no parent does not count.</summary>
    [Test]
    public void ListItemsNeedAListParent() =>
        Gen.OneOf("L", "Div", string.Empty).Sample(static parent =>
        {
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /K {(parent.Length == 0 ? "5 0 R" : "4 0 R")} >>",
                $"<< /S /{parent} /K 5 0 R >>",
                $"<< /S /LI {(parent.Length == 0 ? string.Empty : "/P 4 0 R")} >>");
            using var budget = FuzzInputs.Budget();
            var report = PdfAccessibilityReader.Read(doc, budget.Token);
            return report.GetCount(PdfAccessibilityCode.ListItemOutsideList) == (parent == "L" ? 0 : 1);
        });

    /// <summary>The namespace map applies to each use of a spelling, not just the first element that used it.</summary>
    [Test]
    public void CachedNamespaceFactsApplyToEveryOccurrence() =>
        Gen.Select(Gen.OneOf("/Tag 5 0 R", "/P 5 0 R", "/P 6 0 R", "/P", "null 6 0 R"), Gen.Bool).Sample(static (target, listed) =>
        {
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /K [4 0 R 7 0 R] /Namespaces [{(listed ? "5 0 R 6 0 R" : string.Empty)}] >>",
                "<< /Type /StructElem /S /Tag /NS 5 0 R >>",
                $"<< /Type /Namespace /NS (urn:custom) /RoleMapNS << /Tag [{target}] >> >>",
                $"<< /Type /Namespace /NS ({PdfStructureTypes.Pdf20Namespace}) >>",
                "<< /Type /StructElem /S /Tag /NS 5 0 R >>");
            using var budget = FuzzInputs.Budget();
            using var transaction = StoreTransactions.BeginTransaction(doc.Objects, "Read namespace findings");
            const int occurrences = 2;
            for (var pass = 0; pass < occurrences; pass++)
            {
                var report = PdfAccessibilityReader.Read(doc, budget.Token);
                if (report.GetCount(PdfAccessibilityCode.RoleMapCycle) != (target == "/Tag 5 0 R" ? occurrences : 0)
                    || report.GetCount(PdfAccessibilityCode.RoleMapSameNamespace) != (target == "/P 5 0 R" ? occurrences : 0))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A loop is reported only if the walk encounters its repeated name within the bounded path.</summary>
    [Test]
    public void RootRoleMapWalkIsBounded() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (distance, loop) =>
        {
            const int limit = 32;
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var names = doc.Objects.Names;
            var start = names.Intern("Origin"u8);
            var first = start;
            var map = new PdfDictionary(doc.Objects);
            for (var step = 0; step < distance; step++)
            {
                var next = names.Intern(step.ToString(System.Globalization.CultureInfo.InvariantCulture));
                map.Set(next, PdfValue.FromName(first));
                first = next;
            }

            var facts = AccessibilityStructureScan.ReadRoleMapFacts(map, loop ? start : names.Intern("Other"u8), first, budget.Token);
            var self = AccessibilityStructureScan.ReadRoleMapFacts(map, start, start, budget.Token);
            return self.Cycles && !self.RemapsStandard && facts.Cycles == (loop && distance < limit) && !facts.RemapsStandard;
        });

    /// <summary>Walks an entire tree twice so cached map entries and the scratch collections from an earlier walk see the same findings.</summary>
    [Test]
    public void RoleMapsAndTableFindingsSurvivePoolReuse() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (partTwo, cycles, head, hasScope) =>
        {
            var role = cycles ? "/Mapping /Other /Other /Mapping" : "/Mapping /Sect";
            var space = partTwo ? "/NS 5 0 R" : string.Empty;
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /K [4 0 R] /RoleMap << {role} /P /Div >> /Namespaces [5 0 R] >>",
                $"<< /Type /StructElem /S /Document {space} /K [6 0 R 7 0 R 8 0 R 9 0 R 10 0 R 11 0 R 12 0 R 13 0 R] >>",
                $"<< /Type /Namespace /NS ({PdfStructureTypes.Pdf20Namespace}) >>",
                "<< /Type /StructElem /S /Mapping /P 4 0 R /K 0 >>",
                "<< /Type /StructElem /S /Mapping /P 4 0 R /K 1 >>",
                "<< /Type /StructElem /S /P /P 4 0 R /Lang () >>",
                "<< /Type /StructElem /S /Note /P 4 0 R /K << /Type /OBJR /Obj 3 0 R >> >>",
                "<< /Type /StructElem /S /H /P 4 0 R >>",
                "<< /Type /StructElem /S /H2 /P 4 0 R >>",
                "<< /Type /StructElem /S /Formula /P 4 0 R >>",
                "<< /Type /StructElem /S /Table /P 4 0 R /Pg 3 0 R /K 14 0 R >>",
                "<< /Type /StructElem /S /TR /P 13 0 R /K 15 0 R >>",
                $"<< /Type /StructElem /S /{(head ? "TH" : "TD")} /P 14 0 R /A << /O /Table {(hasScope ? "/Scope /Row" : string.Empty)} >> >>");
            using var budget = FuzzInputs.Budget();
            var tree = PdfStructureTree.Load(doc)!;
            var pools = doc.Objects.ScratchPools;
            const int passes = 2;
            for (var pass = 0; pass < passes; pass++)
            {
                var findings = AccessibilityFindingCollection.Rent(pools);
                var part = partTwo ? PdfUaClaim.Part2 : PdfUaClaim.Part1;
                var state = new AccessibilityStructureState(tree, tree.Root.GetDictionary(KnownName.RoleMap), part, findings, pools, null, null, null, null, null, string.Empty, false, budget.Token);
                AccessibilityStructureScan.Run(ref state);
                var correct = state.Owners is { Count: 1 } && state.TablePages is { Count: 1 } && findings.Counts[(int)PdfAccessibilityCode.RoleMapCycle] == (cycles ? passes : 0)
                    && findings.Counts[(int)PdfAccessibilityCode.TableNoHeaderCells] == (head ? 0 : 1) && findings.Counts[(int)PdfAccessibilityCode.TableHeaderNoScope] == (head && !hasScope ? 1 : 0)
                    && findings.Counts[(int)PdfAccessibilityCode.NoteIdentifierInvalid] == (partTwo ? 0 : 1) && findings.Counts[(int)PdfAccessibilityCode.NoteTypeNotAllowed] == (partTwo ? 1 : 0)
                    && findings.Counts[(int)PdfAccessibilityCode.StandardTypeRemapped] == 1 && findings.Counts[(int)PdfAccessibilityCode.LanguageInvalid] == 1;
                AccessibilityStructureScan.Release(state);
                AccessibilityFindingCollection.Release(pools, findings);
                if (!correct)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A nested table's headers do not establish scope or header IDs for the enclosing table.</summary>
    [Test]
    public void TableFlagsStopAtNestedTables() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (nested, scope, ids) =>
        {
            const int scopeFlag = 2;
            const int headersFlag = 4;
            var table = WtpdfTableScanFuzzTests.Element("Table");
            table.Type = PdfStructureType.Table;
            var child = WtpdfTableScanFuzzTests.Element(nested ? "Table" : "TR", table);
            child.Type = nested ? PdfStructureType.Table : PdfStructureType.TableRow;
            var header = WtpdfTableScanFuzzTests.Element("TH", child);
            header.Type = PdfStructureType.TableHeaderCell;
            header.Attributes = PdfStructureAttributes.None with { Scope = scope ? PdfTableScope.Row : PdfTableScope.None, Headers = ids ? ["other"] : [] };
            var flags = 1 | (scope ? scopeFlag : 0) | (ids ? headersFlag : 0);
            return AccessibilityStructureScan.CollectTableFlags(table, true) == (nested ? 0 : flags);
        });

    /// <summary>Only a name from a known namespace in the dictionary's own document is standard.</summary>
    [Test]
    public void StandardNamesNeedAnOwner() =>
        Gen.Select(Gen.OneOf("P", "UnknownType", "Aside"), Gen.Bool).Sample(static (type, modern) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var name = document.Objects.Names.Intern(type);
            var edition = modern ? PdfStructureTypes.Pdf20Flag : PdfStructureTypes.Pdf17Flag;
            return !AccessibilityStructureScan.IsStandard(new(null), name, edition)
                && AccessibilityStructureScan.IsStandard(document.Catalog, name, edition) == (type == "P" || (modern && type == "Aside"));
        });
}
