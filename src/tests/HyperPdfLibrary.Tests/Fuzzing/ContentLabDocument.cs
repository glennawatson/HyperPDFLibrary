// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Builds a one page document whose resources hold every kind of object content can name, including damaged ones, so a
/// content stream made from <see cref="ContentLabSnippets"/> reaches every operator path.
/// </summary>
internal static class ContentLabDocument
{
    /// <summary>The page resources' object number.</summary>
    private const int ResourcesObject = 4;

    /// <summary>The data of a profile stream that is not an ICC profile.</summary>
    private const string NotAProfile = "not a profile";

    /// <summary>The content of a small tile.</summary>
    private const string TileMark = "0 0 2 2 re f";

    /// <summary>The entries of a pattern with a box and steps.</summary>
    private const string Tile = "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 4 4] /XStep 4 /YStep 4 /Resources << >>";

    /// <summary>The entries of an image dictionary up to its colour space.</summary>
    private const string Image = "/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace ";

    /// <summary>The samples of a two by two gray image, one byte per character.</summary>
    private const string Gray = "\u0001Uw\u007F";

    /// <summary>A Separation space of a spot ink.</summary>
    private const string Spot = "[/Separation /Spot /DeviceRGB << /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 0.5 1] /N 1 >>]";

    /// <summary>A form XObject's entries.</summary>
    private const string Form = "/Type /XObject /Subtype /Form ";

    /// <summary>A form XObject's entries with a box.</summary>
    private const string Boxed = $"{Form}/BBox [0 0 50 50] ";

    /// <summary>The content of a form.</summary>
    private const string FormBody = "0 0 10 10 re f BT /F1 8 Tf (x) Tj ET";

    /// <summary>A Type 3 font dictionary up to its glyphs.</summary>
    private const string Type3 = "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 500 500] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs ";

    /// <summary>A CalGray space.</summary>
    private const string CalGray = "[/CalGray << /WhitePoint [0.95 1 1.09] >>]";

    /// <summary>Paints and selects spaces with every device operator.</summary>
    private const string DevicePaint = "0.5 g 0 0 5 5 re f 1 0 0 rg 0 0 5 5 re f 0 0 0 1 k 0 0 5 5 re f /DeviceGray cs /DeviceRGB CS /DeviceCMYK cs";

    /// <summary>The content of a shape-only Type 3 glyph that draws images and paths.</summary>
    private const string ShapeContent =
        "500 0 0 0 500 500 d1 1 0 0 rg 100 100 200 200 re f 0 0 500 500 re S BI /W 1 /H 1 /IM true /BPC 1 ID \u0001 EI "
        + "BI /W 1 /H 1 /CS /G /BPC 8 ID \u007F EI /ImGray Do /ImMask Do /CsSpot cs";

    /// <summary>A vertical composite font with no font program.</summary>
    private const string VerticalFont =
        "<< /Type /Font /Subtype /Type0 /BaseFont /Vertical /Encoding /Identity-V /DescendantFonts [<< /Type /Font /Subtype /CIDFontType2 "
        + "/BaseFont /Vertical /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> >>] >>";

    /// <summary>The coordinates and function of a shading.</summary>
    private const string Ramp = "/Coords [0 0 10 10] /Function << /FunctionType 2 /Domain [0 1] /N 1 >> >>";

    /// <summary>The shading resources.</summary>
    private const string Shadings =
        "<< /Sh << /ShadingType 2 /ColorSpace /DeviceRGB " + Ramp + " /ShGray << /ShadingType 2 /ColorSpace /DeviceGray " + Ramp
        + " /ShSpot << /ShadingType 2 /ColorSpace /CsSpot " + Ramp + " /ShBad << /ShadingType 9 >> /ShNum 5 >>";

    /// <summary>A shading pattern and damaged patterns written inline.</summary>
    private const string DirectPatterns =
        "/PS << /PatternType 2 /Matrix [1 0 0 1 2 2] /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 4 4] "
        + "/Function << /FunctionType 2 /Domain [0 1] /N 1 >> >> >> /PSBad << /PatternType 2 /Shading << /ShadingType 9 >> >> "
        + "/PSNoDict << /PatternType 2 /Shading 5 >> /PDict << /PatternType 1 >> /PNum 5";

    /// <summary>The resources of a form whose default spaces replace the device spaces.</summary>
    private const string Defaults = $"/Resources << /ColorSpace << /DefaultGray {CalGray} /DefaultRGB [/CalRGB << /WhitePoint [0.95 1 1.09] >>] /DefaultCMYK [/ICCBased << /N 4 >>] >> >>";

    /// <summary>The resources of a form whose default spaces do not fit.</summary>
    private const string BadDefaults = "/Resources << /ColorSpace << /DefaultGray [/CalRGB << /WhitePoint [0.95 1 1.09] >>] /DefaultRGB [/DeviceRGB] "
        + "/DefaultCMYK [/NotASpace] >> >>";

    /// <summary>The resources of a form whose default spaces are patterns, names and device spaces.</summary>
    private const string PatternDefaults = "/Resources << /ColorSpace << /DefaultGray [/Pattern] /DefaultRGB /DeviceRGB /DefaultCMYK [/DeviceCMYK] >> >>";

    /// <summary>The start of a transparency group.</summary>
    private const string Transparency = "/Group << /S /Transparency";

    /// <summary>Stream entries whose predictor cannot be applied.</summary>
    private const string Undecodable = "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Columns 2000000000 >>";

    /// <summary>The samples of an RGB image of four pixels.</summary>
    private const int RgbSamples = 12;

    /// <summary>The samples of a CMYK image of four pixels.</summary>
    private const int CmykSamples = 16;

    /// <summary>The samples of a two ink image of four pixels.</summary>
    private const int DuoSamples = 8;

    /// <summary>The width and height of the large image.</summary>
    private const int LargeSide = 64;

    /// <summary>The digits after the leading one of a number too large for a float.</summary>
    private const int HugeDigits = 45;

    /// <summary>Gets the document bytes.</summary>
    internal static byte[] Bytes { get; } = Build();

    /// <summary>Builds the document.</summary>
    /// <returns>The file.</returns>
    private static byte[] Build()
    {
        List<string> objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R 6 0 R] /D << /OFF [5 0 R] >> >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources 4 0 R >>",
            "<< >>",
            "<< /Type /OCG /Name (Hidden) >>",
            "<< /Type /OCG /Name (Screen only) /Usage << /Print << /PrintState /OFF >> >> >>",
        ];
        var functions = Functions(objects);
        var fonts = Fonts(objects);
        var spaces = ColorSpaces(objects, functions);
        var patterns = Patterns(objects);
        var xobjects = XObjects(objects);
        var states = States(objects, functions);
        const string Properties = "<< /PHidden 5 0 R /PPrint 6 0 R /PDict << /MCID 2 >> >>";
        objects[ResourcesObject - 1] =
            $"<< /ExtGState {states} /XObject {xobjects} /Pattern {patterns} /Shading {Shadings} /ColorSpace {spaces} /Font {fonts} /Properties {Properties} >>";
        return MiniPdf.Build([.. objects]);
    }

    /// <summary>Adds an object and returns its reference.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <param name="body">The object body.</param>
    /// <returns>The reference, such as <c>7 0 R</c>.</returns>
    private static string Add(List<string> objects, string body)
    {
        objects.Add(body);
        return string.Create(CultureInfo.InvariantCulture, $"{objects.Count} 0 R");
    }

    /// <summary>Adds a stream object and returns its reference.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <param name="entries">The dictionary entries.</param>
    /// <param name="data">The stream data.</param>
    /// <returns>The reference.</returns>
    private static string AddStream(List<string> objects, string entries, string data) => Add(objects, MiniPdf.Stream(entries, data));

    /// <summary>Adds the functions that colour spaces and graphics states use.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <returns>The references.</returns>
    private static LabFunctions Functions(List<string> objects) => new(
        Add(objects, "<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>"),
        Add(objects, "<< /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 0.5 1] /N 1 >>"),
        Add(objects, "<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [1 0 0 0] /N 1 >>"),
        AddStream(objects, "/FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1 0 1]", "{ 0 0 }"),
        AddStream(objects, "/FunctionType 4 /Domain [0 1 0 1 0 1 0 1] /Range [0 1 0 1 0 1 0 1]", "{ }"),
        AddStream(objects, "/FunctionType 4 /Domain [0 1 0 1 0 1 0 1 0 1] /Range [0 1 0 1 0 1]", "{ pop pop }"));

    /// <summary>Adds the fonts.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <returns>The font resource dictionary.</returns>
    private static string Fonts(List<string> objects)
    {
        var helvetica = Add(objects, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var colored = AddStream(objects, string.Empty, "500 0 d0 0 0 500 500 re f");
        var shape = AddStream(objects, string.Empty, ShapeContent);
        var recursive = AddStream(objects, string.Empty, "500 0 d0 BT /FT3 500 Tf (c) Tj ET /FT3Own 500 Tf BT (a) Tj ET");
        var procs = $"<< /a {colored} /b {shape} /c {recursive} >>";
        var type3 = Add(objects, $"{Type3}{procs} /Encoding << /Differences [97 /a /b /c /d] >> /FirstChar 97 /LastChar 100 /Widths [500 500 500 500] >>");
        var inner = $"/Resources << /Font << /Inner {helvetica} >> >>";
        var own = Add(objects, $"{Type3}{procs} /Encoding << /Differences [97 /a] >> /FirstChar 97 /LastChar 97 /Widths [500] {inner} >>");
        var vertical = Add(objects, VerticalFont);
        return $"<< /F1 {helvetica} /FT3 {type3} /FT3Own {own} /FV {vertical} /FBad 5 >>";
    }

    /// <summary>Adds the colour spaces.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <param name="functions">The tint functions.</param>
    /// <returns>The colour space resource dictionary.</returns>
    private static string ColorSpaces(List<string> objects, LabFunctions functions)
    {
        var gray = AddStream(objects, "/N 1", NotAProfile);
        var rgb = AddStream(objects, "/N 3", NotAProfile);
        var cmyk = AddStream(objects, "/N 4", NotAProfile);
        string[] entries =
        [
            $"/CsSpot [/Separation /Spot /DeviceRGB {functions.Colours}]",
            $"/CsAll [/Separation /All /DeviceGray {functions.Invert}]",
            $"/CsNone [/Separation /None /DeviceGray {functions.Invert}]",
            $"/CsCyan [/Separation /Cyan /DeviceCMYK {functions.Cyan}]",
            $"/CsBlack [/Separation /Black /DeviceGray {functions.Invert}]",
            $"/CsDuo [/DeviceN [/Cyan /Spot] /DeviceCMYK {functions.Pair}]",
            $"/CsProc [/DeviceN [/Cyan /Magenta /Yellow /Black] /DeviceCMYK {functions.Four}]",
            $"/CsFive [/DeviceN [/A /B /C /D /E] /DeviceRGB {functions.Five}]",
            $"/CsIcc1 [/ICCBased {gray}] /CsIcc3 [/ICCBased {rgb}] /CsIcc4 [/ICCBased {cmyk}]",
            "/CsIdx [/Indexed /DeviceRGB 1 <000000FFFFFF>] /CsLab [/Lab << /WhitePoint [0.95 1 1.09] >>]",
            $"/CsCal {CalGray} /CsPat [/Pattern /DeviceRGB] /CsName /DeviceRGB /CsEmpty []",
        ];
        return $"<< {string.Join(' ', entries)} >>";
    }

    /// <summary>Adds the patterns.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <returns>The pattern resource dictionary.</returns>
    private static string Patterns(List<string> objects)
    {
        const string Stepped = "/PatternType 1 /PaintType 1 /BBox [0 0 4 4] ";
        var coloured = AddStream(objects, Tile, "1 0 0 rg 0 0 2 2 re f /DeviceRGB cs");
        var uncoloured = AddStream(objects, "/PatternType 1 /PaintType 2 /BBox [0 0 4 4] /XStep 4 /YStep 4", $"{TileMark} 1 0 0 RG 0 0 2 2 re S");
        var noBox = AddStream(objects, "/PatternType 1 /PaintType 1 /XStep 4 /YStep 4", TileMark);
        var zeroX = AddStream(objects, $"{Stepped}/XStep 0 /YStep 4", TileMark);
        var zeroY = AddStream(objects, $"{Stepped}/XStep 4 /YStep 0", TileMark);
        var huge = $"1{new string('0', HugeDigits)}";
        var infiniteX = AddStream(objects, $"{Stepped}/XStep {huge} /YStep 4", TileMark);
        var infiniteY = AddStream(objects, $"{Stepped}/XStep 4 /YStep {huge}", TileMark);
        var self = AddStream(objects, $"{Tile} /Matrix [2 0 0 2 0 0]", "0.5 0 0 0.5 0 0 cm /Pattern cs /PSelf scn 0 0 4 4 re f");
        string[] entries =
        [
            $"/PT {coloured} /PU {uncoloured} /PNoBox {noBox} /PZeroX {zeroX} /PZeroY {zeroY} /PInfX {infiniteX} /PInfY {infiniteY} /PSelf {self}",
            DirectPatterns,
        ];
        return $"<< {string.Join(' ', entries)} >>";
    }

    /// <summary>Adds the image and form XObjects.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <returns>The XObject resource dictionary.</returns>
    private static string XObjects(List<string> objects)
    {
        var postScript = AddStream(objects, "/Type /XObject /Subtype /PS", "showpage");
        var images = string.Join(' ', Images(objects));
        var forms = string.Join(' ', Forms(objects));
        return $"<< {images} {forms} /Ps {postScript} /NotAStream 5 >>";
    }

    /// <summary>Adds the images.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <returns>The entries of the XObject dictionary.</returns>
    private static string[] Images(List<string> objects)
    {
        var rgb = new string('\u007F', RgbSamples);
        var four = new string('@', CmykSamples);
        var pair = new string('@', DuoSamples);
        var softMask = AddStream(objects, $"{Image}/DeviceGray", Gray);
        const string Mask = "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ImageMask true /BitsPerComponent 1";
        const string Duo = "[/DeviceN [/Cyan /Spot] /DeviceCMYK << /FunctionType 4 >>]";
        const string Bare = "/Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8";
        var large = $"/Subtype /Image /Width {LargeSide} /Height {LargeSide} /BitsPerComponent 8 /ColorSpace /DeviceGray";
        return
        [
            $"/ImGray {AddStream(objects, $"{Image}/DeviceGray", Gray)}",
            $"/ImRgb {AddStream(objects, $"{Image}/DeviceRGB /Interpolate true", rgb)}",
            $"/ImCmyk {AddStream(objects, $"{Image}/DeviceCMYK", four)}",
            $"/ImSep {AddStream(objects, $"{Image}{Spot}", Gray)}",
            $"/ImNamed {AddStream(objects, $"{Image}/CsSpot", Gray)}",
            $"/ImNamedGray {AddStream(objects, $"{Image}/CsName", rgb)}",
            $"/ImDuo {AddStream(objects, $"{Image}{Duo}", pair)}",
            $"/ImShort {AddStream(objects, $"{Bare} /CS /DeviceGray", Gray)}",
            $"/ImNoSpace {AddStream(objects, Bare, Gray)}",
            $"/ImEmpty {AddStream(objects, $"{Image}[]", Gray)}",
            $"/ImNamedEmpty {AddStream(objects, $"{Image}/CsEmpty", Gray)}",
            $"/ImMask {AddStream(objects, Mask, "\u0001\u007F")}",
            $"/ImSoft {AddStream(objects, $"{Image}{Spot} /SMask {softMask}", Gray)}",
            $"/ImKeyed {AddStream(objects, $"{Image}{Spot} /Mask [0 0]", Gray)}",
            $"/ImUnknown {AddStream(objects, $"{Image}/DeviceGray /Filter /NoSuchDecode", Gray)}",
            $"/ImBroken {AddStream(objects, "/Subtype /Image /Width 0 /Height 0", Gray)}",
            $"/ImIntent {AddStream(objects, $"{Image}/DeviceRGB /Intent /Perceptual", rgb)}",
            $"/ImLarge {AddStream(objects, large, new('3', LargeSide * LargeSide))}",
        ];
    }

    /// <summary>Adds the form XObjects.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <returns>The entries of the XObject dictionary.</returns>
    private static string[] Forms(List<string> objects)
    {
        string[] forms =
        [
            $"/Fm {AddStream(objects, Boxed, FormBody)}",
            $"/FmNoBox {AddStream(objects, $"{Form}/Matrix [1 0 0 1 3 3]", FormBody)}",
            $"/FmIso {AddStream(objects, $"{Boxed}{Transparency} /I true /CS /DeviceRGB >>", FormBody)}",
            $"/FmLab {AddStream(objects, $"{Boxed}{Transparency} /I true /CS /CsLab >>", FormBody)}",
            $"/FmIsoBare {AddStream(objects, $"{Boxed}{Transparency} /I true >>", FormBody)}",
            $"/FmKnock {AddStream(objects, $"{Boxed}{Transparency} /K true >>", FormBody)}",
            $"/FmPlain {AddStream(objects, $"{Boxed}{Transparency} >>", FormBody)}",
            $"/FmNotGroup {AddStream(objects, $"{Boxed}/Group << /S /Other >>", FormBody)}",
            $"/FmHidden {AddStream(objects, $"{Boxed}/OC 5 0 R", FormBody)}",
            $"/FmPrint {AddStream(objects, $"{Boxed}/OC 6 0 R", FormBody)}",
            $"/FmDefaults {AddStream(objects, $"{Boxed}{Defaults}", DevicePaint)}",
            $"/FmBadDefaults {AddStream(objects, $"{Boxed}{BadDefaults}", DevicePaint)}",
            $"/FmPatternDefaults {AddStream(objects, $"{Boxed}{PatternDefaults}", DevicePaint)}",
            $"/FmBadStream {AddStream(objects, $"{Boxed}{Undecodable}", "x")}",
        ];
        var self = string.Create(CultureInfo.InvariantCulture, $"{objects.Count + 1} 0 R");
        return [.. forms, $"/FmSelf {AddStream(objects, $"{Boxed}/Resources << /XObject << /Again {self} >> >>", "q /Again Do Q")}"];
    }

    /// <summary>Adds the graphics states.</summary>
    /// <param name="objects">The objects so far.</param>
    /// <param name="functions">The functions.</param>
    /// <returns>The graphics state resource dictionary.</returns>
    private static string States(List<string> objects, LabFunctions functions)
    {
        const string Group = $"{Form}{Transparency} /CS /DeviceRGB >> ";
        var boxed = AddStream(objects, $"{Group}/BBox [0 0 50 50]", FormBody);
        var unboxed = AddStream(objects, Group, FormBody);
        var noSpace = AddStream(objects, Boxed, FormBody);
        string[] states =
        [
            "/Plain << /LW 3 /LC 1 /LJ 2 /ML 5 /D [[3 2] 1] /CA 1 /ca 1 /FL 1 /SM 0.5 /SA true /BM /Normal /SMask /None >>",
            $"/Tr << /TR2 {functions.Invert} >>",
            "/Op << /OP true /op true /OPM 1 /TK true >> /OpZero << /OP true /op true /OPM 0 >> /OpStroke << /OP true /op false /OPM 1 >>",
            "/OpFill << /op true /OPM 1 >> /Alpha << /ca 0.5 /CA 0.5 /TK true >> /Blend << /BM /Multiply /TK true >>",
            $"/SoftLum << /SMask << /Type /Mask /S /Luminosity /G {boxed} /BC [0.5] /TR {functions.Invert} >> >>",
            $"/SoftPlain << /SMask << /S /Luminosity /G {noSpace} /BC [0.5 0.5 0.5] >> >>",
            $"/SoftAlpha << /SMask << /S /Alpha /G {unboxed} >> >>",
            "/SoftDamaged << /SMask << /S /Alpha >> >>",
            "/Intent << /RI /Saturation /UseBlackPtComp /ON >> /IntentOff << /RI /AbsoluteColorimetric /UseBlackPtComp /OFF >>",
        ];
        return $"<< {string.Join(' ', states)} >>";
    }

    /// <summary>The references of the functions the document uses.</summary>
    /// <param name="Invert">One input to one output, inverted.</param>
    /// <param name="Colours">A tint to RGB.</param>
    /// <param name="Cyan">A tint to CMYK.</param>
    /// <param name="Pair">Two tints to CMYK.</param>
    /// <param name="Four">Four tints to CMYK.</param>
    /// <param name="Five">Five tints to RGB.</param>
    private sealed record LabFunctions(string Invert, string Colours, string Cyan, string Pair, string Four, string Five);
}
