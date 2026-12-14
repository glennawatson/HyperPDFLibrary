// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks primary language, script and region selection without interpreting extensions as regions.</summary>
public sealed class OtLanguagesFuzzTests
{
    /// <summary>Regional variants of a supported primary language select its registered OpenType language system.</summary>
    [Test]
    public void LanguageSystemsIgnoreCaseAndRegion() => Gen.Byte.Sample(static seed =>
    {
        var languages = "ar fa ur ps sd he yi hi mr ne bn pa gu or ta te kn ml tr ro ja ko vi th nl pl az lt lv sr bg ru uk el fr de es it pt sv fi da".Split(' ');
        const string systemNames = "ARA FAR URD PAS SND IWR JII HIN MAR NEP BEN PAN GUJ ORI TAM TEL KAN MAL TRK ROM JAN "
            + "KOR VIT THA NLD PLK AZE LTH LVI SRB BGR RUS UKR ELL FRA DEU ESP ITA PTG SVE FIN DAN";
        var systems = systemNames.Split(' ');
        for (var i = 0; i < languages.Length; i++)
        {
            var at = (i + seed) % languages.Length;
            var tag = OtTag.Of(systems[at]);
            if (OtLanguages.TagFor(languages[at]) != tag || OtLanguages.TagFor($"{languages[at].ToUpperInvariant()}_US") != tag)
            {
                return false;
            }
        }

        return OtLanguages.TagFor(null) == 0 && OtLanguages.TagFor(string.Empty) == 0 && OtLanguages.TagFor("und") == 0;
    });

    /// <summary>Traditional and Hong Kong tags match complete subtags before an extension or private-use singleton only.</summary>
    [Test]
    public void ChineseLanguageSystems() => Gen.Bool.Sample(static upper =>
    {
        var primary = upper ? "ZH" : "zh";
        var prefix = upper ? "ZH_" : "zh-";
        var traditional = OtTag.Of("ZHT");
        var simplified = OtTag.Of("ZHS");
        return OtLanguages.TagFor(primary) == simplified && OtLanguages.TagFor($"{prefix}HK") == OtTag.Of("ZHH")
            && OtLanguages.TagFor($"{prefix}Hant") == traditional && OtLanguages.TagFor($"{prefix}TW") == traditional
            && OtLanguages.TagFor($"{prefix}HK-Hant") == traditional && OtLanguages.TagFor($"{prefix}Hans-x-tw") == simplified
            && OtLanguages.TagFor($"{prefix}chantilly") == simplified && OtLanguages.TagFor($"{prefix}network") == simplified;
    });
}
