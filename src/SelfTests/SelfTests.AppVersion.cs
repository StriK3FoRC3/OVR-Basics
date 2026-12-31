// Self tests: the version text in the header (release and local test builds).
using System.Text.RegularExpressions;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestAppVersion()
    {
        CheckEqual(AppVersion.Format("0.2.1"), "V0.2.1", "A release build shows the plain version");
        CheckEqual(AppVersion.Format("0.2.1-dev.1"), "V0.2.1-dev V1", "The first local test build shows -dev V1");
        CheckEqual(AppVersion.Format("0.2.1-dev.12"), "V0.2.1-dev V12", "The dev number may have more than one digit");
        CheckEqual(AppVersion.Format("0.2.1+abc123"), "V0.2.1", "Build metadata after a plus is not shown");
        CheckEqual(AppVersion.Format(" 0.2.1-dev.3+abc "), "V0.2.1-dev V3", "Spaces and metadata around a dev version are dropped");
        CheckEqual(AppVersion.Format(null), "", "No version gives no text");
        CheckEqual(AppVersion.Format("  "), "", "A blank version gives no text");
        Check(Regex.IsMatch(AppVersion.Text, @"^V\d+\.\d+\.\d+(-dev V\d+)?$"), $"This build has a version text of the known form (\"{AppVersion.Text}\")");
    }
}
