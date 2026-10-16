using System.Globalization;

namespace BATraduction;

public static class L
{
    public static readonly bool French = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";

    public static string T(string french, string english) => French ? french : english;
}
