namespace Game2048.Core;

/// <summary>
/// Describes where one pre-move tile ends up. <paramref name="Consumed"/> is true when the tile
/// was merged into another tile and should disappear at the destination.
/// </summary>
public readonly record struct TileMove(
    int TileId,
    int Value,
    int FromRow,
    int FromCol,
    int ToRow,
    int ToCol,
    bool Consumed);
