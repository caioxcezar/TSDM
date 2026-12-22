using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.TestSupport;

/// <summary>Starts every test process with an English UI culture, so the expected neutral text does not depend
/// on the language of the machine now that TSDM ships translations (ADR-0002). Tests of a translation select
/// their culture themselves.</summary>
internal static class EnglishUiCulture
{
    [ModuleInitializer]
    internal static void Apply()
    {
        var english = CultureInfo.GetCultureInfo("en");
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentUICulture = english;
    }
}
