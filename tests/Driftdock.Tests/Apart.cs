using System.IO;
using System.Runtime.CompilerServices;

namespace Driftdock.Tests;

/// <summary>Keeps the tests apart from a Driftdock that is installed and running on the same PC: other settings, another line for D6Deck.</summary>
static class Apart
{
    [ModuleInitializer] internal static void Now()
    {
        if (Environment.GetEnvironmentVariable("DRIFTDOCK_LIVE") == "1" || Environment.GetEnvironmentVariable("DRIFTDOCK_DATA") is not null) return;
        Environment.SetEnvironmentVariable("DRIFTDOCK_DATA", Directory.CreateTempSubdirectory("driftdock-tests-").FullName);
    }
}
