using System.Globalization;

namespace Game2048.Core;

/// <summary>Persists the best score in %LOCALAPPDATA%\Game2048\best.txt.</summary>
public static class BestScoreStore
{
    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Game2048", "best.txt");

    public static int Load()
    {
        try
        {
            if (File.Exists(FilePath) &&
                int.TryParse(File.ReadAllText(FilePath).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value >= 0)
            {
                return value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A broken save file should never stop the game from starting.
        }

        return 0;
    }

    public static void Save(int bestScore)
    {
        try
        {
            string? directory = Path.GetDirectoryName(FilePath);
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(FilePath, Math.Max(0, bestScore).ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing the best score is preferable to crashing the game.
        }
    }
}
