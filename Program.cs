using Game2048.UI;

namespace Game2048;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Optional QA switch: --demo win | --demo gameover seeds a near-finished board.
        string demo = string.Empty;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--demo" && i + 1 < args.Length)
            {
                demo = args[++i].ToLowerInvariant();
            }
            else if (args[i].StartsWith("--demo=", StringComparison.Ordinal))
            {
                demo = args[i]["--demo=".Length..].ToLowerInvariant();
            }
        }

        using var app = new GameApp(demo);
        app.Run();
    }
}
