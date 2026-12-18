namespace Game2048.Core;

/// <summary>Outcome of a single move attempt.</summary>
public sealed class MoveResult
{
    public static MoveResult NotMoved { get; } = new() { Moved = false, SpawnedTileId = -1 };

    /// <summary>False when the move changed nothing (no tile moved or merged).</summary>
    public bool Moved { get; init; }

    /// <summary>Points earned from merges during this move.</summary>
    public int ScoreGained { get; init; }

    /// <summary>Motion of every tile that existed before the move.</summary>
    public IReadOnlyList<TileMove> Moves { get; init; } = Array.Empty<TileMove>();

    /// <summary>Ids of surviving tiles that doubled in value during this move.</summary>
    public IReadOnlyList<int> MergedTileIds { get; init; } = Array.Empty<int>();

    public int SpawnedTileId { get; init; } = -1;
    public int SpawnedRow { get; init; } = -1;
    public int SpawnedCol { get; init; } = -1;
    public int SpawnedValue { get; init; }

    /// <summary>True only on the move that first creates a 2048 tile.</summary>
    public bool Won { get; init; }

    /// <summary>True when no legal move remains after this move.</summary>
    public bool GameOver { get; init; }
}
