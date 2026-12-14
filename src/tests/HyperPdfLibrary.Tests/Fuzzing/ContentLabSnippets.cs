// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Writes the content snippets that use the objects of <see cref="ContentLabDocument"/>, one byte per character.</summary>
internal static class ContentLabSnippets
{
    /// <summary>A resource name that no dictionary holds.</summary>
    private const string Missing = "Missing";

    /// <summary>The width and height of the large inline image.</summary>
    private const int LargeSide = 64;

    /// <summary>The characters of the string too long for the stack buffer.</summary>
    private const int LongStringLength = 5_000;

    /// <summary>The samples of a two by two gray image.</summary>
    private const string Gray = "\u0000Uªÿ";

    /// <summary>The rows of a two by two stencil mask.</summary>
    private const string Stencil = "\u0000\u0080";

    /// <summary>Paints a rectangle and text with the current colours, filled, stroked and both.</summary>
    private const string PaintColours = " 0 0 5 5 re f 0 0 5 5 re S 0 0 5 5 re B BT /F1 8 Tf (c) Tj 2 Tr (d) Tj 1 Tr (e) Tj ET";

    /// <summary>Hidden optional content that draws text, a shading, forms, images and paths.</summary>
    private const string HiddenEverything =
        "/OC /PHidden BDC BT /F1 12 Tf 4 Tr (Hid den) Tj /FT3 10 Tf (a) Tj 0 Tr (x) Tj ET /Sh sh /Fm Do /ImGray Do "
        + "BI /W 1 /H 1 /CS /G /BPC 8 ID \u007F EI 0 0 5 5 re f 0 0 5 5 re W n EMC";

    /// <summary>Gets the graphics state settings a page can start with.</summary>
    internal static string[] Prefixes { get; } =
    [
        string.Empty,
        "2 w /Plain gs",
        "/Tr gs",
        "/Op gs 0 0 0 0.5 k 0 0.5 0 0.5 K",
        "/OpZero gs 0 0 0 0.5 k 0 0 0 0.5 K",
        "/OpStroke gs /CsSpot cs 0.5 scn /CsSpot CS 0.5 SCN",
        "/OpFill gs /CsDuo cs 0.5 0.5 scn",
        "/Alpha gs",
        "/Blend gs /Op gs",
        "/SoftLum gs",
        "/SoftPlain gs",
        "/SoftAlpha gs /Alpha gs",
        "/SoftDamaged gs /Missing gs",
        "/Intent gs /CsIcc3 cs 0.5 0.5 0.5 sc",
        "500 0 0 0 500 500 d1",
    ];

    /// <summary>Gets every snippet that paints or changes state, each leaving the state it found.</summary>
    internal static string[] All { get; } = Build();

    /// <summary>Collects the snippets.</summary>
    /// <returns>The snippets.</returns>
    private static string[] Build()
    {
        var snippets = new List<string>();
        Paths(snippets);
        Colours(snippets);
        Patterns(snippets);
        XObjects(snippets);
        InlineImages(snippets);
        Text(snippets);
        Marked(snippets);
        States(snippets);
        return [.. snippets.Select(static snippet => $"q {snippet} Q"), "Q Q EMC", "q q /Open BMC", "/T BMC"];
    }

    /// <summary>Adds the path painting snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void Paths(List<string> snippets) => snippets.AddRange(
    [
        "10 10 m 20 20 l 30 10 20 5 10 10 c h f",
        "1 1 m 2 2 3 3 v 4 4 5 5 y S",
        "0 0 10 10 re f*",
        "0 0 10 10 re F",
        "0 0 10 10 re S",
        "0 0 10 10 re B",
        "0 0 10 10 re B*",
        "0 0 m 10 0 l 10 10 l b",
        "0 0 m 10 0 l 10 10 l b*",
        "0 0 m 5 5 l s",
        "0 0 10 10 re W n 0 0 5 5 re f",
        "0 0 10 10 re W* n 0 0 5 5 re f",
        "0 0 10 10 re W f",
        "1 J 5 5 m 5 5 l S",
        "f S B n W n",
        "1 2 l h f",
        "[3 2] 1 d 0 0 m 50 50 l S [3 2] 2 d 0 0 m 5 5 l S",
        "[] 0 d 0 0 m 5 5 l S",
        "[0 0] 0 d 0 0 m 5 5 l S",
        "5 0 d 0 0 m 5 5 l S",
        "2 w 1 J 1 j 4 M 1 i 1 0 0 1 1 1 cm 0 0 m 5 5 l S",
        "/Alpha gs 4 w 0 0 10 10 re B",
    ]);

    /// <summary>Adds the colour snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void Colours(List<string> snippets)
    {
        string[] spaces =
        [
            "CsSpot", "CsAll", "CsNone", "CsCyan", "CsBlack", "CsDuo", "CsProc", "CsFive", "CsIcc1", "CsIcc3", "CsIcc4", "CsIdx", "CsLab",
            "CsCal", "CsPat", "CsName", "DeviceGray", "G", "DeviceRGB", "RGB", "DeviceCMYK", "CMYK", "Pattern", Missing,
        ];
        snippets.AddRange(spaces.Select(static space => $"/{space} cs /{space} CS{PaintColours}"));
        snippets.AddRange(spaces.Select(static space => $"/{space} cs /{space} CS 0 0.5 0 0.5 0.25 sc 0.5 0 0.5 0 0.75 SC{PaintColours}"));
        snippets.AddRange(spaces.Select(static space => $"/{space} cs /{space} CS 0 0 0 0 0 scn 1 1 1 1 1 SCN{PaintColours}"));
        snippets.AddRange(
        [
            $"0.5 g 0.25 G{PaintColours}",
            $"1 0 0 rg 0 1 0 RG{PaintColours}",
            $"0 0 0 1 k 0 1 1 0 K{PaintColours}",
            $"/Perceptual ri 1 0 0 rg{PaintColours}",
            $"5 ri 1 0 0 rg{PaintColours}",
            $"/CsIcc3 cs 1 0 0 sc /Saturation ri /CsIcc3 CS 1 0 0 SC{PaintColours}",
        ]);
    }

    /// <summary>Adds the pattern and shading snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void Patterns(List<string> snippets)
    {
        string[] patterns = ["PT", "PNoBox", "PZeroX", "PZeroY", "PInfX", "PInfY", "PSelf", "PS", "PSBad", "PSNoDict", "PDict", "PNum", Missing];
        snippets.AddRange(patterns.Select(static name =>
            $"/Pattern cs /{name} scn 0 0 20 20 re f /Pattern CS /{name} SCN 0 0 20 20 re S /Sh cs BT /F1 12 Tf /Pattern cs /{name} scn (P) Tj ET"));
        snippets.AddRange(
        [
            "/CsPat cs 1 0 0 /PU scn /CsPat CS 0 1 0 /PU SCN 0 0 20 20 re f 0 0 20 20 re S",
            "/CsPat cs 1 0 0 /PU scn 4 0 0 4 0 0 cm 0 0 20 20 re f",
            "/Pattern cs /PT scn 0.1 0 0 0.1 0 0 cm 0 0 200 200 re f",
            "/Pattern cs /PT scn 0 0 20 20 re f 1 scn 0 0 20 20 re f",
            "/Sh sh",
            "/ShGray sh",
            "/ShSpot sh",
            "/ShBad sh",
            "/ShNum sh",
            "/Missing sh",
        ]);
    }

    /// <summary>Adds the XObject snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void XObjects(List<string> snippets)
    {
        string[] names =
        [
            "ImGray", "ImEmpty", "ImNamedEmpty", "FmIsoBare", "ImRgb", "ImCmyk", "ImSep", "ImNamed", "ImNamedGray", "ImDuo", "ImShort", "ImNoSpace", "ImMask", "ImSoft", "ImKeyed",
            "ImUnknown", "ImBroken", "ImIntent", "ImLarge", "Fm", "FmNoBox", "FmIso", "FmLab", "FmKnock", "FmPlain", "FmNotGroup", "FmHidden",
            "FmPrint", "FmDefaults", "FmBadDefaults", "FmPatternDefaults", "FmBadStream", "FmSelf", "Ps", "NotAStream", Missing,
        ];
        snippets.AddRange(names.Select(static name => $"20 0 0 20 0 0 cm /{name} Do"));
        snippets.AddRange(names.Select(static name => $"/Alpha gs 20 0 0 20 0 0 cm /{name} Do"));
        snippets.AddRange(names.Select(static name => $"/Blend gs 0 0 0 0.5 k /CsSpot cs 0.5 scn /{name} Do"));
        snippets.AddRange(["/CsPat cs /Missing scn /ImMask Do", "/CsPat cs /Missing scn 0 0 5 5 re f", "/OpFill gs /ImSep Do /ImNamed Do /ImDuo Do"]);
    }

    /// <summary>Adds the inline image snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void InlineImages(List<string> snippets)
    {
        var large = new string('3', LargeSide * LargeSide);
        var largeImage = $"BI /W {LargeSide} /H {LargeSide} /CS /G /BPC 8 ID {large} EI";
        snippets.AddRange(
        [
            $"BI /W 2 /H 2 /CS /G /BPC 8 ID {Gray} EI",
            $"BI /W 2 /H 2 /IM true /BPC 1 ID {Stencil} EI",
            $"BI /W 2 /H 2 /CS /CsSpot /BPC 8 ID {Gray} EI",
            $"/OpFill gs BI /W 2 /H 2 /CS /CsSpot /BPC 8 ID {Gray} EI",
            $"BI /W 2 /H 2 /CS /G /BPC 8 /I true /F /NoSuchDecode ID {Gray} EI",
            "BI /W 0 /H 0 ID x EI",
            largeImage,
            $"20 0 0 20 0 0 cm {largeImage}",
            $"/Tr gs BI /W 2 /H 2 /CS /RGB /BPC 8 ID {Gray}{Gray}{Gray} EI",
            $"/CsPat cs /Missing scn BI /W 2 /H 2 /IM true /BPC 1 ID {Stencil} EI",
            "BI >> 5 ID x EI",
        ]);
    }

    /// <summary>Adds the text snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void Text(List<string> snippets)
    {
        var literal = $"(\\n{new string('a', LongStringLength)})";
        var hex = $"<{new string('4', LongStringLength + LongStringLength)}>";
        snippets.AddRange(
        [
            "BT /F1 12 Tf 10 10 Td (Hello World) Tj ET",
            "BT /F1 12 Tf 1 Tr 10 10 Td (S) Tj 2 Tr (B) Tj 3 Tr (I) Tj 9 Tr (N) Tj ET",
            "BT /F1 12 Tf 4 Tr 10 10 Td (A B) Tj 5 Tr (C) Tj 6 Tr (D) Tj 7 Tr (E) Tj ET 0 0 10 10 re f",
            "BT /F1 12 Tf 7 Tr ET",
            "BT /F1 12 Tf 10 Tc 5 Tw 50 Tz 14 TL 3 Ts 1 0 0 1 5 5 Tm T* (a b) ' 1 2 (c d) \" 0 -10 TD <4142> Tj ET",
            "BT /F1 12 Tf [(A) -100 <42> 50.5 /N (C\\101)] TJ 5 TJ 5 Tj (D) ' ET",
            "BT [-100] TJ (x) Tj ET",
            "BT /FBad 12 Tf (x) Tj ET",
            "BT /Missing 12 Tf (x) Tj [(y)] TJ ET",
            "BT /FV 12 Tf <00410042> Tj [<0041> 100 <0042>] TJ ET",
            "BT /FV 12 Tf 4 Tr 2 Tc <0041> Tj ET 0 0 5 5 re f",
            $"BT /F1 1 Tf {literal} Tj {hex} Tj ET",
            "/Alpha gs BT /F1 12 Tf (translucent) Tj [(more)] TJ 4 Tr (clip) Tj 1 Tr (stroke) Tj ET",
            "/Blend gs BT /F1 12 Tf (blend) Tj ET /FT3 500 Tf BT (a) Tj ET",
            "BT /FT3 500 Tf (abcdz) Tj ET",
            "/Alpha gs BT /FT3 500 Tf (b) Tj ET",
            "BT /FT3 500 Tf 3 Tr (a) Tj 4 Tr (ab) Tj ET",
            "BT /FT3Own 500 Tf (a) Tj ET",
            "/CsPat cs 1 0 0 /PU scn BT /FT3 500 Tf (b) Tj ET",
            HiddenEverything,
        ]);
    }

    /// <summary>Adds the marked content snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void Marked(List<string> snippets) => snippets.AddRange(
    [
        "/T BMC EMC",
        "/T /PDict BDC EMC",
        "/T << /MCID 1 /ActualText (fi) >> BDC EMC",
        "/T 5 BDC EMC",
        "/OC /PPrint BDC 0 0 5 5 re f EMC",
        "/OC /PHidden BDC 0 0 5 5 re f /OC /PHidden BDC /T BMC EMC EMC EMC",
        "/OC /PDict BDC 0 0 5 5 re f EMC",
        "/OC 5 BDC EMC",
        "/OC /Missing BDC EMC",
        "/T MP /T /PDict DP",
        "BX 1 2 unknown EX",
    ]);

    /// <summary>Adds the graphics state snippets.</summary>
    /// <param name="snippets">The snippets so far.</param>
    private static void States(List<string> snippets)
    {
        string[] states =
        [
            "Plain", "Tr", "Op", "OpZero", "OpStroke", "OpFill", "Alpha", "Blend", "SoftLum", "SoftPlain", "SoftAlpha", "SoftDamaged",
            "Intent", "IntentOff", Missing,
        ];
        snippets.AddRange(states.Select(static state => $"/{state} gs 0 0 10 10 re B BT /F1 8 Tf (s) Tj ET /Fm Do"));
        snippets.AddRange(states.Select(static state => $"/CsIcc3 cs 1 0 0 sc /{state} gs 0 0 10 10 re f"));
    }
}
