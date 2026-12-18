namespace Game2048.Core;

/// <summary>
/// Pure 2048 rules: sliding, merging, spawning, scoring, win/lose detection and undo.
/// Contains no rendering code so it can be unit tested headlessly.
/// </summary>
public sealed class GameBoard
{
    public const int Size = 4;
    public const int WinValue = 2048;
    public const int MaxUndo = 20;

    private readonly Tile?[,] _grid = new Tile?[Size, Size];
    private readonly List<Snapshot> _undo = new();
    private readonly Random _rng;
    private int _nextId = 1;

    public GameBoard(int bestScore = 0, Random? rng = null)
    {
        BestScore = Math.Max(0, bestScore);
        _rng = rng ?? new Random();
    }

    public int Score { get; private set; }

    /// <summary>High-water mark for this session and previous sessions. Never decreases on undo.</summary>
    public int BestScore { get; private set; }

    /// <summary>True once a 2048 tile has been created in the current game.</summary>
    public bool HasWon { get; private set; }

    /// <summary>True after the player dismisses the win overlay with "Keep Going".</summary>
    public bool WinAcknowledged { get; private set; }

    /// <summary>The win overlay should be shown while this is true.</summary>
    public bool IsWinPending => HasWon && !WinAcknowledged;

    public int MoveCount { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public int UndoDepth => _undo.Count;

    /// <summary>True when the board is full and no two orthogonally adjacent tiles are equal.</summary>
    public bool IsGameOver => !HasAvailableMove();

    /// <summary>Value at a cell, or 0 when empty.</summary>
    public int this[int row, int col] => _grid[row, col]?.Value ?? 0;

    /// <summary>All tiles currently on the board.</summary>
    public IEnumerable<Tile> Tiles
    {
        get
        {
            for (int r = 0; r < Size; r++)
            {
                for (int c = 0; c < Size; c++)
                {
                    if (_grid[r, c] is { } tile)
                    {
                        yield return tile;
                    }
                }
            }
        }
    }

    public int TileCount => Tiles.Count();

    /// <summary>Starts a fresh game with two tiles. The best score is preserved.</summary>
    public void NewGame()
    {
        ClearGrid();
        _undo.Clear();
        _nextId = 1;
        Score = 0;
        MoveCount = 0;
        HasWon = false;
        WinAcknowledged = false;

        SpawnRandomTile();
        SpawnRandomTile();
    }

    /// <summary>Dismisses the win overlay and lets the player keep building past 2048.</summary>
    public void ContinueAfterWin()
    {
        if (HasWon)
        {
            WinAcknowledged = true;
        }
    }

    /// <summary>Attempts a move and spawns a new tile when anything actually changed.</summary>
    public MoveResult Move(Direction direction) => MoveInternal(direction, spawnTile: true);

    /// <summary>Test hook: performs a move without spawning a random tile.</summary>
    internal MoveResult MoveWithoutSpawn(Direction direction) => MoveInternal(direction, spawnTile: false);

    /// <summary>Restores the state from before the last successful move.</summary>
    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        Snapshot snapshot = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);

        ClearGrid();
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                if (snapshot.Values[r, c] != 0)
                {
                    _grid[r, c] = new Tile(snapshot.Ids[r, c], snapshot.Values[r, c], r, c);
                }
            }
        }

        Score = snapshot.Score;
        _nextId = snapshot.NextId;
        MoveCount = snapshot.MoveCount;
        HasWon = snapshot.HasWon;
        WinAcknowledged = snapshot.WinAcknowledged;
        return true;
    }

    private MoveResult MoveInternal(Direction direction, bool spawnTile)
    {
        // While the win overlay is up (or the game is over) the board is frozen.
        if (IsWinPending || IsGameOver)
        {
            return MoveResult.NotMoved;
        }

        Snapshot snapshot = CaptureSnapshot();
        var moves = new List<TileMove>(Size * Size);
        var mergedIds = new List<int>(4);
        int gained = 0;
        bool changed = false;
        bool newlyWon = false;

        for (int line = 0; line < Size; line++)
        {
            // Collect existing tiles in traversal order, starting from the edge we move toward.
            var ordered = new List<Tile>(Size);
            for (int i = 0; i < Size; i++)
            {
                (int r, int c) = LineCoord(direction, line, i);
                if (_grid[r, c] is { } tile)
                {
                    ordered.Add(tile);
                }
            }

            // Rebuild the line from scratch; tile references are still held in "ordered".
            for (int i = 0; i < Size; i++)
            {
                (int r, int c) = LineCoord(direction, line, i);
                _grid[r, c] = null;
            }

            int write = 0;
            int read = 0;
            while (read < ordered.Count)
            {
                Tile first = ordered[read];
                (int targetRow, int targetCol) = LineCoord(direction, line, write);
                int fromRow = first.Row;
                int fromCol = first.Col;
                int oldValue = first.Value;

                bool mergesWithNext = read + 1 < ordered.Count && ordered[read + 1].Value == oldValue;
                if (mergesWithNext)
                {
                    Tile second = ordered[read + 1];
                    int newValue = oldValue * 2;

                    // Both tiles slide onto the target cell; the second one is consumed on arrival.
                    moves.Add(new TileMove(first.Id, oldValue, fromRow, fromCol, targetRow, targetCol, Consumed: false));
                    moves.Add(new TileMove(second.Id, oldValue, second.Row, second.Col, targetRow, targetCol, Consumed: true));

                    first.Value = newValue;
                    first.Row = targetRow;
                    first.Col = targetCol;
                    _grid[targetRow, targetCol] = first;

                    gained += newValue;
                    mergedIds.Add(first.Id);
                    changed = true;
                    if (!HasWon && newValue >= WinValue)
                    {
                        newlyWon = true;
                    }

                    write++;
                    read += 2;
                }
                else
                {
                    if (fromRow != targetRow || fromCol != targetCol)
                    {
                        changed = true;
                    }

                    moves.Add(new TileMove(first.Id, oldValue, fromRow, fromCol, targetRow, targetCol, Consumed: false));
                    first.Row = targetRow;
                    first.Col = targetCol;
                    _grid[targetRow, targetCol] = first;

                    write++;
                    read++;
                }
            }
        }

        if (!changed)
        {
            return MoveResult.NotMoved;
        }

        // Snapshot was captured before any mutation, so undo rewinds both the move and the spawn.
        PushUndo(snapshot);

        Score += gained;
        if (Score > BestScore)
        {
            BestScore = Score;
        }

        MoveCount++;

        if (newlyWon)
        {
            HasWon = true;
            WinAcknowledged = false;
        }

        Tile? spawned = spawnTile ? SpawnRandomTile() : null;

        return new MoveResult
        {
            Moved = true,
            ScoreGained = gained,
            Moves = moves,
            MergedTileIds = mergedIds,
            SpawnedTileId = spawned?.Id ?? -1,
            SpawnedRow = spawned?.Row ?? -1,
            SpawnedCol = spawned?.Col ?? -1,
            SpawnedValue = spawned?.Value ?? 0,
            Won = newlyWon,
            GameOver = IsGameOver,
        };
    }

    private Tile? SpawnRandomTile()
    {
        var empty = new List<(int Row, int Col)>(Size * Size);
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                if (_grid[r, c] is null)
                {
                    empty.Add((r, c));
                }
            }
        }

        if (empty.Count == 0)
        {
            return null;
        }

        (int row, int col) = empty[_rng.Next(empty.Count)];
        int value = _rng.Next(10) == 0 ? 4 : 2; // 90% twos, 10% fours
        var tile = new Tile(_nextId++, value, row, col);
        _grid[row, col] = tile;
        return tile;
    }

    private bool HasAvailableMove()
    {
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                Tile? tile = _grid[r, c];
                if (tile is null)
                {
                    return true;
                }

                if (r + 1 < Size && _grid[r + 1, c]?.Value == tile.Value)
                {
                    return true;
                }

                if (c + 1 < Size && _grid[r, c + 1]?.Value == tile.Value)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (int Row, int Col) LineCoord(Direction direction, int line, int index) => direction switch
    {
        Direction.Left => (line, index),
        Direction.Right => (line, Size - 1 - index),
        Direction.Up => (index, line),
        Direction.Down => (Size - 1 - index, line),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    private Snapshot CaptureSnapshot()
    {
        var snapshot = new Snapshot
        {
            Score = Score,
            NextId = _nextId,
            MoveCount = MoveCount,
            HasWon = HasWon,
            WinAcknowledged = WinAcknowledged,
        };

        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                if (_grid[r, c] is { } tile)
                {
                    snapshot.Values[r, c] = tile.Value;
                    snapshot.Ids[r, c] = tile.Id;
                }
            }
        }

        return snapshot;
    }

    private void PushUndo(Snapshot snapshot)
    {
        if (_undo.Count >= MaxUndo)
        {
            _undo.RemoveAt(0);
        }

        _undo.Add(snapshot);
    }

    private void ClearGrid()
    {
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                _grid[r, c] = null;
            }
        }
    }

    /// <summary>Test helper: builds a board from an explicit 4x4 grid (0 = empty).</summary>
    internal static GameBoard FromValues(int[,] values, int bestScore = 0, Random? rng = null)
    {
        if (values.GetLength(0) != Size || values.GetLength(1) != Size)
        {
            throw new ArgumentException($"Grid must be {Size}x{Size}.", nameof(values));
        }

        var board = new GameBoard(bestScore, rng);
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                int value = values[r, c];
                if (value == 0)
                {
                    continue;
                }

                if (value < 2 || (value & (value - 1)) != 0)
                {
                    throw new ArgumentException("Tile values must be 0 or a power of two >= 2.", nameof(values));
                }

                board._grid[r, c] = new Tile(board._nextId++, value, r, c);
            }
        }

        return board;
    }

    private sealed class Snapshot
    {
        public int[,] Values { get; } = new int[Size, Size];
        public int[,] Ids { get; } = new int[Size, Size];
        public int Score { get; init; }
        public int NextId { get; init; }
        public int MoveCount { get; init; }
        public bool HasWon { get; init; }
        public bool WinAcknowledged { get; init; }
    }
}
