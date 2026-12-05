using System.Globalization;

namespace TS3PackageFusion;

public static class L
{
    public static bool IsFrench => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
    public static string T(string french, string english) => IsFrench ? french : english;
}
