using System.Globalization;
using TS3PackageFusion;
using Xunit;

namespace TS3PackageFusion.Tests;

public sealed class LocalizationTests
{
    [Theory]
    [InlineData("fr-FR", "français")]
    [InlineData("fr-CA", "français")]
    [InlineData("en-US", "English")]
    [InlineData("de-DE", "English")]
    [InlineData("ja-JP", "English")]
    public void Uses_french_only_for_french_ui_languages(string culture, string expected)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(expected, L.T("français", "English"));
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}
