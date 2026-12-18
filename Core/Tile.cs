namespace Game2048.Core;

/// <summary>A single numbered tile on the board. Identity is preserved while it slides.</summary>
public sealed class Tile
{
    internal Tile(int id, int value, int row, int col)
    {
        Id = id;
        Value = value;
        Row = row;
        Col = col;
    }

    /// <summary>Stable identity used by the renderer to animate slides.</summary>
    public int Id { get; internal set; }

    public int Value { get; internal set; }

    public int Row { get; internal set; }

    public int Col { get; internal set; }
}
