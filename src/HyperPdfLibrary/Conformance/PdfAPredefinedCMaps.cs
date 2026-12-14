// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Conformance;

/// <summary>
/// The predefined CMaps PDF/A allows a composite font to name, with the character collection each uses in PDF 1.4, PDF
/// 1.7 and PDF 2.0 (ISO 32000-1, 9.7.5.2, Table 118; ISO 32000-2, Table 116). PDF 1.4 does not define the UTF-16 CMaps.
/// </summary>
internal static class PdfAPredefinedCMaps
{
    /// <summary>The registry of every predefined character collection.</summary>
    internal const string Registry = "Adobe";

    /// <summary>The SimplifiedChinese character collection.</summary>
    private const string SimplifiedChinese = "GB1";

    /// <summary>Character collection supplement 5.</summary>
    private const int Supplement5 = 5;

    /// <summary>Character collection supplement 2.</summary>
    private const int Supplement2 = 2;

    /// <summary>Character collection supplement 4.</summary>
    private const int Supplement4 = 4;

    /// <summary>The TraditionalChinese character collection.</summary>
    private const string TraditionalChinese = "CNS1";

    /// <summary>Character collection supplement 7.</summary>
    private const int Supplement7 = 7;

    /// <summary>Character collection supplement 3.</summary>
    private const int Supplement3 = 3;

    /// <summary>The Japanese character collection.</summary>
    private const string Japanese = "Japan1";

    /// <summary>Character collection supplement 9.</summary>
    private const int Supplement9 = 9;

    /// <summary>The PDF/A part based on PDF 1.4.</summary>
    private const int Part1 = 1;

    /// <summary>The PDF/A part based on PDF 2.0.</summary>
    private const int Part4 = 4;

    /// <summary>The PDF 2.0 ordering of the Korean collection, which replaced Korea1.</summary>
    private const string Pdf20Korean = "KR";

    /// <summary>The ordering of the Korean collection before PDF 2.0.</summary>
    private const string Korean = "Korea1";

    /// <summary>The character collection and supplements for each case-sensitive CMap name.</summary>
    private static readonly Dictionary<string, CollectionRow> Rows = new(StringComparer.Ordinal)
    {
        ["83pv-RKSJ-H"] = new(Japanese, 1, 1, Supplement7),
        ["90ms-RKSJ-H"] = new(Japanese, Supplement2, Supplement2, Supplement7),
        ["90ms-RKSJ-V"] = new(Japanese, Supplement2, Supplement2, Supplement7),
        ["90msp-RKSJ-H"] = new(Japanese, Supplement2, Supplement2, Supplement7),
        ["90msp-RKSJ-V"] = new(Japanese, Supplement2, Supplement2, Supplement7),
        ["90pv-RKSJ-H"] = new(Japanese, 1, 1, Supplement7),
        ["Add-RKSJ-H"] = new(Japanese, 1, 1, Supplement7),
        ["Add-RKSJ-V"] = new(Japanese, 1, 1, Supplement7),
        ["B5pc-H"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["B5pc-V"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["CNS-EUC-H"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["CNS-EUC-V"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["ETen-B5-H"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["ETen-B5-V"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["ETenms-B5-H"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["ETenms-B5-V"] = new(TraditionalChinese, 0, 0, Supplement7),
        ["EUC-H"] = new(Japanese, 1, 1, Supplement7),
        ["EUC-V"] = new(Japanese, 1, 1, Supplement7),
        ["Ext-RKSJ-H"] = new(Japanese, Supplement2, Supplement2, Supplement7),
        ["Ext-RKSJ-V"] = new(Japanese, Supplement2, Supplement2, Supplement7),
        ["GB-EUC-H"] = new(SimplifiedChinese, 0, 0, Supplement5),
        ["GB-EUC-V"] = new(SimplifiedChinese, 0, 0, Supplement5),
        ["GBK-EUC-H"] = new(SimplifiedChinese, Supplement2, Supplement2, Supplement5),
        ["GBK-EUC-V"] = new(SimplifiedChinese, Supplement2, Supplement2, Supplement5),
        ["GBK2K-H"] = new(SimplifiedChinese, Supplement4, Supplement4, Supplement5),
        ["GBK2K-V"] = new(SimplifiedChinese, Supplement4, Supplement4, Supplement5),
        ["GBKp-EUC-H"] = new(SimplifiedChinese, Supplement2, Supplement2, Supplement5),
        ["GBKp-EUC-V"] = new(SimplifiedChinese, Supplement2, Supplement2, Supplement5),
        ["GBpc-EUC-H"] = new(SimplifiedChinese, 0, 0, Supplement5),
        ["GBpc-EUC-V"] = new(SimplifiedChinese, 0, 0, Supplement5),
        ["H"] = new(Japanese, 1, 1, Supplement7),
        ["HKscs-B5-H"] = new(TraditionalChinese, Supplement3, Supplement3, Supplement7),
        ["HKscs-B5-V"] = new(TraditionalChinese, Supplement3, Supplement3, Supplement7),
        ["Identity-H"] = new("Identity", 0, 0, 0),
        ["Identity-V"] = new("Identity", 0, 0, 0),
        ["KSC-EUC-H"] = new(Korean, 0, 0, Supplement9),
        ["KSC-EUC-V"] = new(Korean, 0, 0, Supplement9),
        ["KSCms-UHC-H"] = new(Korean, 1, 1, Supplement9),
        ["KSCms-UHC-HW-H"] = new(Korean, 1, 1, Supplement9),
        ["KSCms-UHC-HW-V"] = new(Korean, 1, 1, Supplement9),
        ["KSCms-UHC-V"] = new(Korean, 1, 1, Supplement9),
        ["KSCpc-EUC-H"] = new(Korean, 0, 0, Supplement9),
        ["UniCNS-UCS2-H"] = new(TraditionalChinese, Supplement3, Supplement3, Supplement7),
        ["UniCNS-UCS2-V"] = new(TraditionalChinese, Supplement3, Supplement3, Supplement7),
        ["UniCNS-UTF16-H"] = new(TraditionalChinese, -1, Supplement4, Supplement7),
        ["UniCNS-UTF16-V"] = new(TraditionalChinese, -1, Supplement4, Supplement7),
        ["UniGB-UCS2-H"] = new(SimplifiedChinese, Supplement4, Supplement4, Supplement5),
        ["UniGB-UCS2-V"] = new(SimplifiedChinese, Supplement4, Supplement4, Supplement5),
        ["UniGB-UTF16-H"] = new(SimplifiedChinese, -1, Supplement4, Supplement5),
        ["UniGB-UTF16-V"] = new(SimplifiedChinese, -1, Supplement4, Supplement5),
        ["UniJIS-UCS2-H"] = new(Japanese, Supplement4, Supplement4, Supplement7),
        ["UniJIS-UCS2-HW-H"] = new(Japanese, Supplement4, Supplement4, Supplement7),
        ["UniJIS-UCS2-HW-V"] = new(Japanese, Supplement4, Supplement4, Supplement7),
        ["UniJIS-UCS2-V"] = new(Japanese, Supplement4, Supplement4, Supplement7),
        ["UniJIS-UTF16-H"] = new(Japanese, -1, Supplement5, Supplement7),
        ["UniJIS-UTF16-V"] = new(Japanese, -1, Supplement5, Supplement7),
        ["UniKS-UCS2-H"] = new(Korean, 1, 1, Supplement9),
        ["UniKS-UCS2-V"] = new(Korean, 1, 1, Supplement9),
        ["UniKS-UTF16-H"] = new(Korean, -1, Supplement2, Supplement9),
        ["UniKS-UTF16-V"] = new(Korean, -1, Supplement2, Supplement9),
        ["V"] = new(Japanese, 1, 1, Supplement7),
    };

    /// <summary>Determines whether a name is a predefined CMap.</summary>
    /// <param name="name">The CMap name.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsPredefined(string name) => Rows.ContainsKey(name);

    /// <summary>Gets the character collection a predefined CMap uses for a PDF/A part.</summary>
    /// <param name="name">The CMap name.</param>
    /// <param name="part">The PDF/A part: 1 reads PDF 1.4, 4 reads PDF 2.0, the others PDF 1.7.</param>
    /// <returns>The collection, or null when the name is not predefined in that version.</returns>
    internal static PdfACMapCollection? Collection(string name, int part)
    {
        if (!Rows.TryGetValue(name, out var row))
        {
            return null;
        }

        var supplement = part switch
        {
            Part1 => row.Pdf14,
            Part4 => row.Pdf20,
            _ => row.Pdf17,
        };
        if (supplement < 0)
        {
            return null;
        }

        var ordering = part == Part4 && row.Ordering == Korean ? Pdf20Korean : row.Ordering;
        return new(ordering, supplement);
    }

    /// <summary>A predefined collection's supplements in the three PDF editions.</summary>
    /// <param name="Ordering">The collection name.</param>
    /// <param name="Pdf14">The PDF 1.4 supplement, or -1 when absent.</param>
    /// <param name="Pdf17">The PDF 1.7 supplement.</param>
    /// <param name="Pdf20">The PDF 2.0 supplement.</param>
    private readonly record struct CollectionRow(string Ordering, int Pdf14, int Pdf17, int Pdf20);
}
