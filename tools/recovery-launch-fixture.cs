using System;
using System.IO;
using System.Reflection;

internal static class RecoveryLaunchFixture
{
    private static int Main()
    {
        string directory = Environment.GetEnvironmentVariable("DESKBOX_TEST_LAUNCH_MARKERS");
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return 1;
        string name = Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location);
        File.WriteAllText(Path.Combine(directory, name + ".started"), name);
        return 0;
    }
}
