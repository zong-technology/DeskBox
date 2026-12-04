using System.IO;
using System.Reflection;

internal static class RecoveryLaunchFixture
{
    private static int Main()
    {
        string executable = Assembly.GetExecutingAssembly().Location;
        string name = Path.GetFileNameWithoutExtension(executable);
        File.WriteAllText(Path.ChangeExtension(executable, ".started"), name);
        return 0;
    }
}
