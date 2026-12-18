using System.Globalization;
using System.Numerics;
using Game2048.Core;
using Raylib_cs;

namespace Game2048.UI;

/// <summary>
/// "2048 POP!" front-end: a sticker-club take on 2048. The whole scene is laid out on a fixed
/// 600x800 logical canvas, then letterboxed and scaled into any window size. Stickers are drawn
/// procedurally (rounded polygons, hard shadows, rotated type) so the look needs no bitmaps.
/// </summary>
internal sealed class GameApp : IDisposable
{
    private const int LogicalWidth = 600;
    private const int LogicalHeight = 800;

    private const float MarqueeHeight = 30f;

    // Board geometry: 15 + 114 + 14 + 114 + 14 + 114 + 14 + 114 + 15 = 528.
    private const float BoardX = 36f;
    private const float BoardY = 200f;
    private const float BoardSize = 528f;
    private const float BoardRadius = 26f;
    private const float BoardBorder = 4f;
    private const float BoardPadding = 15f;
    private const float CellGap = 14f;
    private const float CellSize = 114f;
    private const float TileRadius = 15f;

    private const float SlideDuration = 0.115f;
    private const float PopDuration = 0.17f;
    private const float OverlayFadeDuration = 0.26f;
    private const float NudgeDuration = 0.20f;
    private const float SwipeThreshold = 28f;

    private const float OverlayTagY = 334f;
    private const float OverlayTitleY = 428f;
    private const float OverlaySubtitleY = 488f;
    private const float OverlayButtonsY = 526f;

    private static readonly Rectangle BoardRect = new(BoardX, BoardY, BoardSize, BoardSize);
    private static readonly Rectangle NewGameRect = new(300f, 130f, 150f, 44f);
    private static readonly Rectangle UndoRect = new(460f, 130f, 104f, 44f);
    private static readonly Rectangle ScoreCardRect = new(330f, 44f, 110f, 68f);
    private static readonly Rectangle BestCardRect = new(452f, 46f, 110f, 68f);
    private static readonly Rectangle StickerRailRect = new(36f, 742f, 528f, 50f);
    private const float ScoreCardRotation = -2.5f;
    private const float BestCardRotation = 2.2f;

    private static readonly int[] RailValues = { 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048 };
    private static readonly string[] RailLabels = { "2", "4", "8", "16", "32", "64", "128", "256", "512", "1K", "2K" };

    private RenderTexture2D _target;
    private FontBook _fonts = null!;
    private GameBoard _board = null!;
    private bool _windowReady;

    private float _scale = 1f;
    private Rectangle _dest = new(0f, 0f, LogicalWidth, LogicalHeight);
    private Vector2 _mouse;

    private MoveAnimation? _animation;
    private OverlayKind _overlayKind;
    private float _overlayReadyAt;

    private int _scorePopupAmount;
    private float _scorePopupStart = -100f;

    private bool _nudgeActive;
    private Direction _nudgeDirection;
    private float _nudgeStart;

    private bool _swipeActive;
    private Vector2 _swipeStart;

    private float _newGameHover;
    private float _undoHover;
    private float _overlayPrimaryHover;
    private float _overlaySecondaryHover;

    private int _lastSavedBest;
    private bool _handCursor;
    private readonly string _demo;
    private bool _suppressBestSave;

    // Juice state
    private readonly List<Particle> _particles = new();
    private readonly List<(Vector2 Center, int Value)> _pendingMergeBursts = new();
    private readonly Random _fxRng = new(1337);
    private float _pendingMergeBurstTime = -1f;
    private float _pendingWinBurstAt = -1f;
    private float _shakeStart = -10f;
    private float _shakeStrength;
    private int _comboCount;
    private float _comboExpireAt;
    private float _comboBadgeStart = -10f;
    private int _topTileValue;
    private int _milestoneHitValue;
    private float _milestoneHitAt = -10f;

    private enum OverlayKind
    {
        None,
        Win,
        GameOver,
    }

    private sealed class MoveAnimation
    {
        public float StartTime { get; init; }
        public float SlideDuration { get; init; }
        public IReadOnlyList<TileMove> Moves { get; init; } = Array.Empty<TileMove>();
        public HashSet<int> MergedIds { get; init; } = new();
        public HashSet<int> NewTileIds { get; init; } = new();
    }

    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Size;
        public float Rotation;
        public float Spin;
        public float Age;
        public float Life;
        public float Gravity;
        public Color Color;
        public int Shape;
    }

    private Rectangle OverlayPrimaryRect => _overlayKind == OverlayKind.Win
        ? new Rectangle(131f, OverlayButtonsY, 180f, 46f)
        : new Rectangle(156f, OverlayButtonsY, 164f, 46f);

    private Rectangle OverlaySecondaryRect => _overlayKind == OverlayKind.Win
        ? new Rectangle(323f, OverlayButtonsY, 146f, 46f)
        : new Rectangle(332f, OverlayButtonsY, 112f, 46f);

    private bool OverlaySecondaryEnabled => _overlayKind == OverlayKind.Win || _board.CanUndo;

    /// <param name="demo">Optional QA mode: "win" or "gameover" seeds a near-finished board.</param>
    public GameApp(string demo = "")
    {
        _demo = demo;
    }

    public void Run()
    {
        string assetsDirectory = Path.Combine(AppContext.BaseDirectory, "Assets");

        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(LogicalWidth, LogicalHeight, "2048 POP!");
        _windowReady = true;
        Raylib.SetWindowMinSize(480, 640);
        Raylib.SetTargetFPS(60);
        Raylib.SetExitKey(KeyboardKey.Escape);

        _target = Raylib.LoadRenderTexture(LogicalWidth, LogicalHeight);
        Texture2D targetTexture = _target.Texture;
        Raylib.SetTextureFilter(targetTexture, TextureFilter.Bilinear);
        _target.Texture = targetTexture;

        string iconPath = Path.Combine(assetsDirectory, "icon.png");
        if (File.Exists(iconPath))
        {
            Image icon = Raylib.LoadImage(iconPath);
            Raylib.SetWindowIcon(icon);
            Raylib.UnloadImage(icon);
        }

        _fonts = FontBook.Load(assetsDirectory);
        _board = new GameBoard(bestScore: BestScoreStore.Load());
        _lastSavedBest = _board.BestScore;
        float startTime = (float)Raylib.GetTime();
        if (!TryStartDemo())
        {
            StartNewGame(startTime);
        }

        while (!Raylib.WindowShouldClose())
        {
            float now = (float)Raylib.GetTime();
            float dt = MathF.Min(Raylib.GetFrameTime(), 0.05f);

            UpdateViewport();
            _mouse = MapMouseToLogical(Raylib.GetMousePosition());
            HandleInput(now, dt);
            UpdateEffects(now, dt);
            Render(now);
        }

        Dispose();
    }

    public void Dispose()
    {
        if (!_windowReady)
        {
            return;
        }

        _windowReady = false;
        _fonts?.Dispose();
        Raylib.UnloadRenderTexture(_target);
        Raylib.CloseWindow();
    }

    // ---------------------------------------------------------------------
    // State transitions
    // ---------------------------------------------------------------------

    private void StartNewGame(float now)
    {
        _board.NewGame();
        _animation = new MoveAnimation
        {
            StartTime = now,
            SlideDuration = 0f,
            NewTileIds = _board.Tiles.Select(t => t.Id).ToHashSet(),
        };
        ResetEffects(clearParticles: true);
        _topTileValue = _board.Tiles.Max(t => t.Value);
    }

    private void Undo()
    {
        if (!_board.Undo())
        {
            return;
        }

        _animation = null;
        ResetEffects(clearParticles: true);
        _topTileValue = _board.Tiles.Max(t => t.Value);
    }

    private void ResetEffects(bool clearParticles)
    {
        _overlayKind = OverlayKind.None;
        _scorePopupAmount = 0;
        _nudgeActive = false;
        _swipeActive = false;
        _overlayPrimaryHover = 0f;
        _overlaySecondaryHover = 0f;
        _comboCount = 0;
        _comboExpireAt = 0f;
        _comboBadgeStart = -10f;
        _shakeStrength = 0f;
        _shakeStart = -10f;
        _pendingMergeBursts.Clear();
        _pendingMergeBurstTime = -1f;
        _pendingWinBurstAt = -1f;
        _milestoneHitAt = -10f;
        _milestoneHitValue = 0;
        if (clearParticles)
        {
            _particles.Clear();
        }
    }

    private void TryMove(Direction direction, float now)
    {
        if (_overlayKind != OverlayKind.None)
        {
            return;
        }

        MoveResult result = _board.Move(direction);
        if (!result.Moved)
        {
            _nudgeActive = true;
            _nudgeDirection = direction;
            _nudgeStart = now;
            return;
        }

        _nudgeActive = false;
        _animation = new MoveAnimation
        {
            StartTime = now,
            SlideDuration = SlideDuration,
            Moves = result.Moves,
            MergedIds = result.MergedTileIds.ToHashSet(),
            NewTileIds = result.SpawnedTileId >= 0 ? new HashSet<int> { result.SpawnedTileId } : new HashSet<int>(),
        };

        if (result.ScoreGained > 0)
        {
            _scorePopupAmount = result.ScoreGained;
            _scorePopupStart = now;

            _comboCount = now <= _comboExpireAt ? _comboCount + 1 : 1;
            _comboExpireAt = now + 2.4f;
            _comboBadgeStart = now;

            int biggestMerge = 0;
            _pendingMergeBursts.Clear();
            foreach (int id in result.MergedTileIds)
            {
                Tile? merged = _board.Tiles.FirstOrDefault(t => t.Id == id);
                if (merged is null)
                {
                    continue;
                }

                biggestMerge = Math.Max(biggestMerge, merged.Value);
                _pendingMergeBursts.Add((CellCenter(merged.Row, merged.Col, BoardX, BoardY), merged.Value));
            }

            _pendingMergeBurstTime = now + SlideDuration;
            if (biggestMerge >= 128)
            {
                _shakeStart = now + SlideDuration * 0.6f;
                _shakeStrength = biggestMerge >= 1024 ? 6f : biggestMerge >= 512 ? 5f : 3.5f;
            }
        }

        int newTop = _board.Tiles.Max(t => t.Value);
        if (newTop > _topTileValue)
        {
            _topTileValue = newTop;
            _milestoneHitAt = now + SlideDuration;
            _milestoneHitValue = newTop;
        }

        float overlayDelay = SlideDuration + PopDuration + 0.06f;
        if (result.Won)
        {
            _overlayKind = OverlayKind.Win;
            _overlayReadyAt = now + overlayDelay;
            _overlayPrimaryHover = 0f;
            _overlaySecondaryHover = 0f;
            _pendingWinBurstAt = _overlayReadyAt + 0.02f;
        }
        else if (result.GameOver)
        {
            _overlayKind = OverlayKind.GameOver;
            _overlayReadyAt = now + overlayDelay;
            _overlayPrimaryHover = 0f;
            _overlaySecondaryHover = 0f;
        }
        else
        {
            _overlayKind = OverlayKind.None;
        }

        PersistBestScore();
    }

    private void KeepGoing(float now)
    {
        _board.ContinueAfterWin();
        _overlayPrimaryHover = 0f;
        _overlaySecondaryHover = 0f;

        if (_board.IsGameOver)
        {
            _overlayKind = OverlayKind.GameOver;
            _overlayReadyAt = now + 0.15f;
        }
        else
        {
            _overlayKind = OverlayKind.None;
        }
    }

    /// <summary>Seeds a deterministic near-end board so overlays can be previewed quickly.</summary>
    private bool TryStartDemo()
    {
        int[,]? grid = _demo switch
        {
            "win" => new int[,]
            {
                { 1024, 1024, 0, 0 },
                { 8, 16, 32, 64 },
                { 4, 8, 16, 32 },
                { 2, 4, 8, 16 },
            },
            "gameover" => new int[,]
            {
                { 2, 4, 2, 4 },
                { 4, 2, 4, 2 },
                { 2, 4, 2, 8 },
                { 2, 2, 8, 16 },
            },
            _ => null,
        };

        if (grid is null)
        {
            return false;
        }

        _board = GameBoard.FromValues(grid, bestScore: _board.BestScore);
        _lastSavedBest = _board.BestScore;
        _suppressBestSave = true;
        _animation = null;
        ResetEffects(clearParticles: true);
        _topTileValue = _board.Tiles.Max(t => t.Value);
        return true;
    }

    private void PersistBestScore()
    {
        if (_suppressBestSave)
        {
            return;
        }

        if (_board.BestScore > _lastSavedBest)
        {
            BestScoreStore.Save(_board.BestScore);
            _lastSavedBest = _board.BestScore;
        }
    }

    // ---------------------------------------------------------------------
    // Effects
    // ---------------------------------------------------------------------

    private void UpdateEffects(float now, float dt)
    {
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            Particle particle = _particles[i];
            particle.Age += dt;
            if (particle.Age >= particle.Life)
            {
                _particles.RemoveAt(i);
                continue;
            }

            particle.Velocity.Y += particle.Gravity * dt;
            particle.Velocity *= MathF.Exp(-1.3f * dt);
            particle.Position += particle.Velocity * dt;
            particle.Rotation += particle.Spin * dt;
            _particles[i] = particle;
        }

        if (_pendingMergeBursts.Count > 0 && now >= _pendingMergeBurstTime)
        {
            foreach ((Vector2 center, int value) in _pendingMergeBursts)
            {
                SpawnMergeBurst(center, value);
            }

            _pendingMergeBursts.Clear();
            _pendingMergeBurstTime = -1f;
        }

        if (_pendingWinBurstAt >= 0f && now >= _pendingWinBurstAt)
        {
            SpawnWinBurst();
            _pendingWinBurstAt = -1f;
        }
    }

    private float NextFloat() => _fxRng.NextSingle();

    private void SpawnMergeBurst(Vector2 center, int value)
    {
        int count = 12 + Math.Min(10, (int)MathF.Log2(Math.Max(2, value)));
        for (int i = 0; i < count; i++)
        {
            float angle = NextFloat() * MathF.Tau;
            float speed = 95f + NextFloat() * 215f;
            _particles.Add(new Particle
            {
                Position = center + new Vector2((NextFloat() - 0.5f) * 28f, (NextFloat() - 0.5f) * 28f),
                Velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle) - 0.35f) * speed,
                Size = 6f + NextFloat() * 5.5f,
                Rotation = NextFloat() * 360f,
                Spin = (NextFloat() - 0.5f) * 720f,
                Age = 0f,
                Life = 0.5f + NextFloat() * 0.35f,
                Gravity = 500f,
                Color = Theme.Confetti[_fxRng.Next(Theme.Confetti.Length)],
                Shape = _fxRng.Next(3),
            });
        }
    }

    private void SpawnWinBurst()
    {
        var origin = new Vector2(300f, 430f);
        for (int i = 0; i < 90; i++)
        {
            float angle = -MathF.PI * 0.5f + (NextFloat() - 0.5f) * MathF.PI * 2f;
            float speed = 180f + NextFloat() * 380f;
            _particles.Add(new Particle
            {
                Position = origin + new Vector2((NextFloat() - 0.5f) * 80f, (NextFloat() - 0.5f) * 60f),
                Velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed,
                Size = 6f + NextFloat() * 6f,
                Rotation = NextFloat() * 360f,
                Spin = (NextFloat() - 0.5f) * 900f,
                Age = 0f,
                Life = 0.9f + NextFloat() * 0.6f,
                Gravity = 440f,
                Color = Theme.Confetti[_fxRng.Next(Theme.Confetti.Length)],
                Shape = _fxRng.Next(3),
            });
        }
    }

    // ---------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------

    private void HandleInput(float now, float dt)
    {
        float overlayAlpha = OverlayAlpha(now);
        UpdateHover(now, dt, overlayAlpha);

        if (Raylib.IsKeyPressed(KeyboardKey.R))
        {
            StartNewGame(now);
            UpdateCursor(0f);
            return;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.U) || Raylib.IsKeyPressed(KeyboardKey.Z) || Raylib.IsKeyPressed(KeyboardKey.Backspace))
        {
            Undo();
            UpdateCursor(0f);
            return;
        }

        bool confirmPressed =
            Raylib.IsKeyPressed(KeyboardKey.Enter) ||
            Raylib.IsKeyPressed(KeyboardKey.KpEnter) ||
            Raylib.IsKeyPressed(KeyboardKey.Space);

        if (_overlayKind != OverlayKind.None)
        {
            if (confirmPressed)
            {
                if (_overlayKind == OverlayKind.Win)
                {
                    KeepGoing(now);
                }
                else
                {
                    StartNewGame(now);
                }

                UpdateCursor(OverlayAlpha(now));
                return;
            }
        }
        else
        {
            // Direction keys also react to OS key-repeat so a held key keeps sliding stickers.
            Direction? direction = null;
            if (DirectionPressed(KeyboardKey.Left) || DirectionPressed(KeyboardKey.A))
            {
                direction = Direction.Left;
            }
            else if (DirectionPressed(KeyboardKey.Right) || DirectionPressed(KeyboardKey.D))
            {
                direction = Direction.Right;
            }
            else if (DirectionPressed(KeyboardKey.Up) || DirectionPressed(KeyboardKey.W))
            {
                direction = Direction.Up;
            }
            else if (DirectionPressed(KeyboardKey.Down) || DirectionPressed(KeyboardKey.S))
            {
                direction = Direction.Down;
            }

            if (direction is { } dir)
            {
                TryMove(dir, now);
            }
        }

        if (Raylib.IsMouseButtonReleased(MouseButton.Left))
        {
            if (Raylib.CheckCollisionPointRec(_mouse, NewGameRect))
            {
                StartNewGame(now);
                UpdateCursor(0f);
                return;
            }

            if (Raylib.CheckCollisionPointRec(_mouse, UndoRect))
            {
                if (_board.CanUndo)
                {
                    Undo();
                }

                UpdateCursor(0f);
                return;
            }

            if (_overlayKind != OverlayKind.None && overlayAlpha > 0.3f)
            {
                if (Raylib.CheckCollisionPointRec(_mouse, OverlayPrimaryRect))
                {
                    if (_overlayKind == OverlayKind.Win)
                    {
                        KeepGoing(now);
                    }
                    else
                    {
                        StartNewGame(now);
                    }

                    UpdateCursor(0f);
                    return;
                }

                if (Raylib.CheckCollisionPointRec(_mouse, OverlaySecondaryRect))
                {
                    if (_overlayKind == OverlayKind.Win)
                    {
                        StartNewGame(now);
                        UpdateCursor(0f);
                        return;
                    }

                    if (_board.CanUndo)
                    {
                        Undo();
                        UpdateCursor(0f);
                        return;
                    }
                }
            }
        }

        // Mouse / touch swipe on the board.
        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
        {
            _swipeActive = _overlayKind == OverlayKind.None && Raylib.CheckCollisionPointRec(_mouse, BoardRect);
            _swipeStart = _mouse;
        }

        if (_swipeActive)
        {
            if (Raylib.IsMouseButtonReleased(MouseButton.Left))
            {
                _swipeActive = false;
                Vector2 delta = _mouse - _swipeStart;
                if (_overlayKind == OverlayKind.None && delta.Length() >= SwipeThreshold)
                {
                    Direction dir;
                    if (MathF.Abs(delta.X) >= MathF.Abs(delta.Y))
                    {
                        dir = delta.X > 0 ? Direction.Right : Direction.Left;
                    }
                    else
                    {
                        dir = delta.Y > 0 ? Direction.Down : Direction.Up;
                    }

                    TryMove(dir, now);
                }
            }
            else if (!Raylib.IsMouseButtonDown(MouseButton.Left) || _overlayKind != OverlayKind.None)
            {
                _swipeActive = false;
            }
        }

        UpdateCursor(OverlayAlpha(now));
    }

    private static bool DirectionPressed(KeyboardKey key) =>
        Raylib.IsKeyPressed(key) || Raylib.IsKeyPressedRepeat(key);

    private void UpdateHover(float now, float dt, float overlayAlpha)
    {
        _newGameHover = Approach(_newGameHover, Raylib.CheckCollisionPointRec(_mouse, NewGameRect) ? 1f : 0f, dt);
        _undoHover = Approach(_undoHover, _board.CanUndo && Raylib.CheckCollisionPointRec(_mouse, UndoRect) ? 1f : 0f, dt);

        if (_overlayKind != OverlayKind.None && overlayAlpha > 0.25f)
        {
            _overlayPrimaryHover = Approach(_overlayPrimaryHover, Raylib.CheckCollisionPointRec(_mouse, OverlayPrimaryRect) ? 1f : 0f, dt);
            _overlaySecondaryHover = Approach(
                _overlaySecondaryHover,
                OverlaySecondaryEnabled && Raylib.CheckCollisionPointRec(_mouse, OverlaySecondaryRect) ? 1f : 0f,
                dt);
        }
        else
        {
            _overlayPrimaryHover = Approach(_overlayPrimaryHover, 0f, dt);
            _overlaySecondaryHover = Approach(_overlaySecondaryHover, 0f, dt);
        }
    }

    private void UpdateCursor(float overlayAlpha)
    {
        bool clickable = Raylib.CheckCollisionPointRec(_mouse, NewGameRect) ||
                         (_board.CanUndo && Raylib.CheckCollisionPointRec(_mouse, UndoRect));

        if (_overlayKind != OverlayKind.None && overlayAlpha > 0.3f)
        {
            clickable |= Raylib.CheckCollisionPointRec(_mouse, OverlayPrimaryRect);
            clickable |= OverlaySecondaryEnabled && Raylib.CheckCollisionPointRec(_mouse, OverlaySecondaryRect);
        }

        if (clickable != _handCursor)
        {
            _handCursor = clickable;
            Raylib.SetMouseCursor(clickable ? MouseCursor.PointingHand : MouseCursor.Default);
        }
    }

    // ---------------------------------------------------------------------
    // Rendering
    // ---------------------------------------------------------------------

    private void UpdateViewport()
    {
        float width = Raylib.GetScreenWidth();
        float height = Raylib.GetScreenHeight();
        if (width <= 0f || height <= 0f)
        {
            _scale = 1f;
            _dest = new Rectangle(0f, 0f, LogicalWidth, LogicalHeight);
            return;
        }

        _scale = MathF.Min(width / LogicalWidth, height / LogicalHeight);
        float scaledWidth = LogicalWidth * _scale;
        float scaledHeight = LogicalHeight * _scale;
        _dest = new Rectangle((width - scaledWidth) * 0.5f, (height - scaledHeight) * 0.5f, scaledWidth, scaledHeight);
    }

    private Vector2 MapMouseToLogical(Vector2 windowMouse) =>
        new((windowMouse.X - _dest.X) / _scale, (windowMouse.Y - _dest.Y) / _scale);

    private void Render(float now)
    {
        Raylib.BeginTextureMode(_target);
        Raylib.ClearBackground(Theme.Paper);
        DrawScene(now);
        Raylib.EndTextureMode();

        Raylib.BeginDrawing();
        Raylib.ClearBackground(Theme.Letterbox);
        Raylib.DrawTexturePro(
            _target.Texture,
            new Rectangle(0f, 0f, LogicalWidth, -LogicalHeight),
            _dest,
            Vector2.Zero,
            0f,
            Color.White);
        Raylib.EndDrawing();
    }

    private void DrawScene(float now)
    {
        DrawBackdrop(now);
        DrawBoard(now);
        DrawHeader(now);
        DrawStickerRail(now);
        DrawComboBadge(now);
        DrawOverlay(now);
        DrawParticles();
        DrawMarquee(now);
        DrawScorePopup(now);
    }

    private static void DrawBackdrop(float now)
    {
        // Halftone dot grid
        for (int row = 0, y = 52; y <= 792; y += 28, row++)
        {
            int startX = row % 2 == 0 ? 14 : 28;
            for (int x = startX; x <= 592; x += 28)
            {
                Raylib.DrawCircleV(new Vector2(x, y), 2f, Theme.PaperDot);
            }
        }

        // Big colour shapes peeking out from behind the panels
        Raylib.DrawCircleV(new Vector2(612f, 74f), 96f, Theme.Ink);
        Raylib.DrawCircleV(new Vector2(612f, 74f), 92f, Theme.Cobalt);
        Raylib.DrawCircleV(new Vector2(590f, 800f), 80f, Theme.Ink);
        Raylib.DrawCircleV(new Vector2(590f, 800f), 76f, Theme.Mint);
        DrawStickerShape(new Rectangle(-64f, 690f, 180f, 46f), 12f, -28f, Theme.Pink, 3f, 0f, new Vector2(4f, 5f));

        // Tiny breathing sparkles
        DrawStar4(20f, 58f, 11f + 1.2f * MathF.Sin(now * 2.2f), Theme.Pink, outline: true);
        DrawStar4(580f, 746f, 10f + 1f * MathF.Sin(now * 2.6f + 1f), Theme.Acid, outline: true);
    }

    private void DrawMarquee(float now)
    {
        Raylib.BeginScissorMode(0, 0, LogicalWidth, (int)MarqueeHeight);
        Raylib.DrawRectangle(0, 0, LogicalWidth, (int)MarqueeHeight, Theme.Ink);

        const string phrase = "ARROWS / WASD TO MOVE  *  U TO UNDO  *  R TO RESTART  *  DRAG TO SWIPE  *  ";
        const float fontSize = 19f;
        const float spacing = 0.5f;
        float width = Raylib.MeasureTextEx(_fonts.Chip, phrase, fontSize, spacing).X;
        float offset = width > 0f ? now * 44f % width : 0f;
        for (int i = 0; i < 2; i++)
        {
            DrawText(_fonts.Chip, phrase, 8f + i * width - offset, (MarqueeHeight - fontSize) / 2f, fontSize, Theme.Acid, spacing);
        }

        Raylib.EndScissorMode();
        Raylib.DrawRectangle(0, (int)MarqueeHeight, LogicalWidth, 3, Theme.Pink);
    }

    private void DrawHeader(float now)
    {
        // Title with hard pink offset shadow
        DrawText(_fonts.Display, "2048", 34f + 5f, 24f + 5f, 100f, Theme.Pink);
        DrawText(_fonts.Display, "2048", 34f, 24f, 100f, Theme.Ink);

        // "POP!" badge slapped across the corner of the title
        DrawStickerShape(new Rectangle(265f, 55f, 62f, 30f), 9f, 10f, Theme.Cobalt, 3f, 0f, new Vector2(0f, 3f));
        DrawTextRotated(_fonts.Chip, "POP!", 296f, 70f, 18f, Theme.Cream, 10f, 0.3f);

        DrawScoreCard(ScoreCardRect, ScoreCardRotation, "SCORE", _board.Score.ToString(CultureInfo.InvariantCulture), Theme.Acid);
        DrawScoreCard(BestCardRect, BestCardRotation, "BEST", _board.BestScore.ToString(CultureInfo.InvariantCulture), Theme.Pink);

        // Tagline with an acid marker swipe behind "2048!"
        const string prefix = "MERGE STICKERS TO ";
        const string tail = "2048!";
        const float tagSize = 24f;
        const float tagX = 38f;
        const float tagY = 152f;
        Vector2 prefixSize = Raylib.MeasureTextEx(_fonts.Semi, prefix, tagSize, 0f);
        Vector2 tailSize = Raylib.MeasureTextEx(_fonts.Semi, tail, tagSize, 0f);
        DrawRoundedRect(new Rectangle(tagX + prefixSize.X - 4f, tagY - 13f, tailSize.X + 8f, 26f), 6f, -1.5f, Theme.Acid);
        DrawText(_fonts.Semi, prefix, tagX, tagY - tagSize / 2f, tagSize, Theme.Ink);
        DrawText(_fonts.Semi, tail, tagX + prefixSize.X, tagY - tagSize / 2f, tagSize, Theme.Ink);

        DrawButton(NewGameRect, "NEW GAME", primary: true, enabled: true, _newGameHover);
        DrawButton(UndoRect, "UNDO", primary: false, enabled: _board.CanUndo, _undoHover);
    }

    private void DrawScoreCard(Rectangle rect, float rotation, string label, string value, Color fill)
    {
        Vector2 center = new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
        DrawStickerShape(rect, 14f, rotation, fill, 3f, 0f, new Vector2(3f, 5f));

        Vector2 labelPosition = center + RotateVector(new Vector2(0f, -16f), rotation);
        DrawTextRotated(_fonts.Semi, label, labelPosition.X, labelPosition.Y, 19f, Theme.Ink, rotation, 1.3f);

        float fontSize = 38f;
        Vector2 measured = Raylib.MeasureTextEx(_fonts.Chip, value, fontSize, 0f);
        float maxWidth = rect.Width - 22f;
        if (measured.X > maxWidth)
        {
            fontSize *= maxWidth / measured.X;
        }

        Vector2 valuePosition = center + RotateVector(new Vector2(0f, 11f), rotation);
        DrawTextRotated(_fonts.Chip, value, valuePosition.X, valuePosition.Y, fontSize, Theme.Ink, rotation);
    }

    private void DrawScorePopup(float now)
    {
        if (_scorePopupAmount <= 0)
        {
            return;
        }

        float t = (now - _scorePopupStart) / 0.95f;
        if (t < 0f || t >= 1f)
        {
            return;
        }

        float eased = EaseOutCubic(t);
        float alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        float scale = 0.55f + 0.45f * EaseOutBack(Math.Clamp(t / 0.22f, 0f, 1f));

        string text = "+" + _scorePopupAmount.ToString(CultureInfo.InvariantCulture);
        float fontSize = 26f * scale;
        Vector2 measured = Raylib.MeasureTextEx(_fonts.Chip, text, fontSize, 0f);
        float width = measured.X + 24f * scale;
        float height = 32f * scale;
        // Pops out of the top edge of the score card and floats up over the marquee.
        var center = new Vector2(385f, 40f - 24f * eased);
        float rotation = -9f + 6f * eased;

        var rect = new Rectangle(center.X - width / 2f, center.Y - height / 2f, width, height);
        DrawStickerShape(rect, 10f * scale, rotation, Theme.White, 2.5f, 0f, new Vector2(0f, 3f * scale), alpha);
        DrawTextRotated(_fonts.Chip, text, center.X, center.Y, fontSize, Raylib.Fade(Theme.Ink, alpha), rotation);
    }

    private void DrawButton(Rectangle rect, string label, bool primary, bool enabled, float hover)
    {
        float hoverEase = Smooth(hover);
        bool pressed = enabled && Raylib.IsMouseButtonDown(MouseButton.Left) && Raylib.CheckCollisionPointRec(_mouse, rect);

        if (!enabled)
        {
            DrawRoundedRect(rect, 12f, 0f, Theme.DisabledText);
            DrawRoundedRect(InsetRect(rect, 3f), 9f, 0f, Theme.DisabledFill);
            DrawTextCentered(_fonts.Chip, label, rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, 21f, Theme.DisabledText, 0.3f);
            return;
        }

        Color fill;
        Color textColor;
        if (primary)
        {
            fill = pressed ? Theme.CobaltPressed : Raylib.ColorLerp(Theme.Cobalt, Theme.CobaltHover, hoverEase);
            textColor = Theme.Cream;
        }
        else
        {
            fill = pressed ? Theme.AcidPressed : Raylib.ColorLerp(Theme.White, Theme.Acid, hoverEase);
            textColor = Theme.Ink;
        }

        float lift = pressed ? 2f : -2f * hoverEase;
        float shadow = pressed ? 2f : 4f + 2f * hoverEase;
        var body = new Rectangle(rect.X, rect.Y + lift, rect.Width, rect.Height);
        DrawStickerShape(body, 12f, 0f, fill, 3f, 0f, new Vector2(0f, shadow));
        DrawTextCentered(_fonts.Chip, label, body.X + body.Width / 2f, body.Y + body.Height / 2f, 21f, textColor, 0.3f);
    }

    private void DrawBoard(float now)
    {
        Vector2 offset = BoardOffset(now);
        float boardX = BoardX + offset.X;
        float boardY = BoardY + offset.Y;

        DrawRoundedRect(new Rectangle(boardX, boardY + 8f, BoardSize, BoardSize), BoardRadius, 0f, Raylib.Fade(Theme.Ink, 0.9f));
        DrawRoundedRect(new Rectangle(boardX, boardY, BoardSize, BoardSize), BoardRadius, 0f, Theme.Ink);
        DrawRoundedRect(
            new Rectangle(boardX + BoardBorder, boardY + BoardBorder, BoardSize - BoardBorder * 2f, BoardSize - BoardBorder * 2f),
            BoardRadius - BoardBorder,
            0f,
            Theme.Board);

        for (int row = 0; row < GameBoard.Size; row++)
        {
            for (int col = 0; col < GameBoard.Size; col++)
            {
                Rectangle cell = CellRect(row, col, boardX, boardY);
                DrawRoundedRect(cell, 14f, 0f, Theme.SlotOuter);
                DrawRoundedRect(InsetRect(cell, 2.5f), 11.5f, 0f, Theme.SlotInner);
                Vector2 center = CellCenter(row, col, boardX, boardY);
                Raylib.DrawCircleV(center, 3.2f, Theme.SlotDot);
            }
        }

        DrawTiles(now, boardX, boardY);
    }

    private Vector2 BoardOffset(float now)
    {
        Vector2 offset = Vector2.Zero;

        if (_nudgeActive)
        {
            float t = (now - _nudgeStart) / NudgeDuration;
            if (t >= 1f)
            {
                _nudgeActive = false;
            }
            else
            {
                offset += DirectionVector(_nudgeDirection) * (MathF.Sin(t * MathF.PI * 2f) * (1f - t) * 6f);
            }
        }

        if (_shakeStrength > 0f)
        {
            float t = (now - _shakeStart) / 0.3f;
            if (t >= 1f)
            {
                _shakeStrength = 0f;
            }
            else if (t >= 0f)
            {
                float decay = (1f - t) * (1f - t);
                offset += new Vector2(MathF.Sin(now * 73.1f), MathF.Cos(now * 61.7f)) * (_shakeStrength * decay);
            }
        }

        return offset;
    }

    private void DrawTiles(float now, float boardX, float boardY)
    {
        if (_animation is { } animation)
        {
            float elapsed = now - animation.StartTime;
            if (elapsed < animation.SlideDuration)
            {
                float t = Math.Clamp(elapsed / animation.SlideDuration, 0f, 1f);
                float eased = EaseOutCubic(t);
                foreach (TileMove move in animation.Moves)
                {
                    Vector2 from = CellCenter(move.FromRow, move.FromCol, boardX, boardY);
                    Vector2 to = CellCenter(move.ToRow, move.ToCol, boardX, boardY);
                    Vector2 position = Vector2.Lerp(from, to, eased);
                    float tilt = (to.X - from.X) / (CellSize + CellGap) * 3.2f * MathF.Sin(MathF.PI * t);
                    float alpha = move.Consumed ? 1f - 0.35f * t * t * t : 1f;
                    DrawTileAt(position, move.Value, 1f, 1f, tilt, alpha, now);
                }

                return;
            }

            float popT = Math.Clamp((elapsed - animation.SlideDuration) / PopDuration, 0f, 1f);
            if (popT >= 1f)
            {
                _animation = null;
            }
            else
            {
                foreach (Tile tile in _board.Tiles)
                {
                    float scaleX = 1f;
                    float scaleY = 1f;
                    float rotation = 0f;
                    float direction = tile.Id % 2 == 0 ? 1f : -1f;

                    if (animation.NewTileIds.Contains(tile.Id))
                    {
                        float scale = 0.35f + 0.65f * EaseOutBack(popT);
                        scaleX = scale;
                        scaleY = scale;
                        rotation = direction * 9f * (1f - EaseOutCubic(popT));
                    }
                    else if (animation.MergedIds.Contains(tile.Id))
                    {
                        float wave = MathF.Sin(popT * MathF.PI);
                        scaleX = 1f + 0.18f * wave;
                        scaleY = 1f - 0.13f * wave;
                        rotation = direction * 4.5f * MathF.Sin(popT * MathF.PI * 2f) * (1f - popT);
                    }

                    Vector2 center = CellCenter(tile.Row, tile.Col, boardX, boardY);
                    DrawTileAt(center, tile.Value, scaleX, scaleY, rotation, 1f, now);
                }

                return;
            }
        }

        foreach (Tile tile in _board.Tiles)
        {
            Vector2 center = CellCenter(tile.Row, tile.Col, boardX, boardY);
            DrawTileAt(center, tile.Value, 1f, 1f, 0f, 1f, now);
        }
    }

    private void DrawTileAt(Vector2 center, int value, float scaleX, float scaleY, float rotationDeg, float alpha, float now)
    {
        float minScale = MathF.Min(scaleX, scaleY);
        float width = CellSize * scaleX;
        float height = CellSize * scaleY;
        var rect = new Rectangle(center.X - width / 2f, center.Y - height / 2f, width, height);
        float radius = TileRadius * minScale;

        if (value >= GameBoard.WinValue)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(now * 2.8f);
            float expand = 4f + 2f * pulse;
            DrawRoundedRect(
                new Rectangle(rect.X - expand, rect.Y - expand, rect.Width + expand * 2f, rect.Height + expand * 2f),
                radius + expand,
                rotationDeg,
                Raylib.Fade(Theme.Acid, alpha * (0.32f + 0.22f * pulse)));
        }

        DrawStickerShape(rect, radius, rotationDeg, Theme.TileBackground(value), 3f, 3f, new Vector2(0f, 4f * scaleY), alpha);

        string text = value.ToString(CultureInfo.InvariantCulture);
        float baseSize = TileFontSize(value);
        Vector2 measured = Raylib.MeasureTextEx(_fonts.Display, text, baseSize, 0f);
        const float faceTextWidth = CellSize - 24f;
        if (measured.X > faceTextWidth)
        {
            baseSize *= faceTextWidth / measured.X;
        }

        float fontScale = (scaleX + scaleY) * 0.5f;
        DrawTextRotated(_fonts.Display, text, center.X, center.Y, baseSize * fontScale, Raylib.Fade(Theme.TileForeground(value), alpha), rotationDeg);

        if (value >= GameBoard.WinValue)
        {
            // Four tiny sparkles pinned to the corners of the legendary sticker.
            float halfW = width / 2f - 2f;
            float halfH = height / 2f - 2f;
            Color[] starColors = { Theme.Pink, Theme.Cyan, Theme.Acid, Theme.Mint };
            for (int i = 0; i < 4; i++)
            {
                float dx = i is 0 or 3 ? -halfW : halfW;
                float dy = i < 2 ? -halfH : halfH;
                Vector2 point = center + RotateVector(new Vector2(dx, dy), rotationDeg);
                float pulse = 0.78f + 0.22f * MathF.Sin(now * 3.4f + i * 1.7f);
                DrawStar4(point.X, point.Y, 5.4f * minScale * pulse, Raylib.Fade(starColors[i], alpha), outline: true);
            }
        }
    }

    private static float TileFontSize(int value) => value switch
    {
        < 100 => 74f,
        < 1000 => 50f,
        < 10000 => 38f,
        < 100000 => 30f,
        < 1000000 => 25f,
        _ => 21f,
    };

    private void DrawStickerRail(float now)
    {
        DrawRoundedRect(new Rectangle(StickerRailRect.X, StickerRailRect.Y + 4f, StickerRailRect.Width, StickerRailRect.Height), 14f, 0f, Theme.Ink);
        DrawRoundedRect(StickerRailRect, 14f, 0f, Theme.Ink);
        DrawRoundedRect(InsetRect(StickerRailRect, 3f), 11f, 0f, Theme.Cream);

        int highest = _topTileValue;
        int currentValue = Math.Min(highest, 2048);
        const float tileW = 34f;
        const float tileH = 30f;
        const float gap = 8f;
        float startX = StickerRailRect.X + (StickerRailRect.Width - (RailValues.Length * tileW + (RailValues.Length - 1) * gap)) / 2f;
        float centerY = StickerRailRect.Y + StickerRailRect.Height / 2f;

        for (int i = 0; i < RailValues.Length; i++)
        {
            int value = RailValues[i];
            bool reached = value <= highest;
            bool current = value == currentValue && highest >= 2;
            float scale = current ? 1.1f : 1f;
            if (current && _milestoneHitValue == value)
            {
                float p = (now - _milestoneHitAt) / 0.5f;
                if (p >= 0f && p < 1f)
                {
                    scale *= 1f + 0.3f * MathF.Sin(p * MathF.PI);
                }
            }

            float centerX = startX + i * (tileW + gap) + tileW / 2f;
            float width = tileW * scale;
            float height = tileH * scale;
            var rect = new Rectangle(centerX - width / 2f, centerY - height / 2f, width, height);

            if (reached)
            {
                DrawStickerShape(rect, 8f * scale, 0f, Theme.TileBackground(value), 2.4f, 0f, current ? new Vector2(0f, 2.5f) : Vector2.Zero);
                string label = RailLabels[i];
                float fontSize = (label.Length <= 2 ? 15f : 11.5f) * scale;
                float maxWidth = width - 8f * scale;
                Vector2 measured = Raylib.MeasureTextEx(_fonts.Chip, label, fontSize, 0f);
                if (measured.X > maxWidth)
                {
                    fontSize *= maxWidth / measured.X;
                }

                DrawTextCentered(_fonts.Chip, label, centerX, centerY, fontSize, Theme.TileForeground(value));
            }
            else
            {
                DrawRoundedRect(rect, 8f, 0f, Theme.GhostOuter);
                DrawRoundedRect(InsetRect(rect, 2f), 6f, 0f, Theme.GhostInner);
                DrawTextCentered(_fonts.Chip, RailLabels[i], centerX, centerY, RailLabels[i].Length <= 2 ? 15f : 11.5f, Theme.GhostText);
            }

            if (current)
            {
                float starX = MathF.Min(centerX + width / 2f, StickerRailRect.X + StickerRailRect.Width - 14f);
                float starY = StickerRailRect.Y + 13f;
                float pulse = 1f + 0.12f * MathF.Sin(now * 4f);
                DrawStar4(starX, starY, 7.5f * pulse, Theme.Acid, outline: true);
            }
        }
    }

    private void DrawComboBadge(float now)
    {
        if (_comboCount < 2 || now >= _comboExpireAt)
        {
            return;
        }

        float t = now - _comboBadgeStart;
        float pop = EaseOutBack(Math.Clamp(t / 0.22f, 0f, 1f));
        float fade = Math.Clamp((_comboExpireAt - now) / 0.3f, 0f, 1f);
        float scale = 0.75f + 0.25f * pop;
        float wobble = MathF.Sin(t * 22f) * 3f * (1f - Math.Clamp(t / 0.35f, 0f, 1f));

        string text = $"COMBO x{_comboCount}!";
        float textWidth = Raylib.MeasureTextEx(_fonts.Chip, text, 18f, 0.2f).X;
        float width = (textWidth + 28f) * scale;
        float height = 34f * scale;
        var center = new Vector2(124f, BoardY);
        float rotation = -5f + wobble;
        var rect = new Rectangle(center.X - width / 2f, center.Y - height / 2f, width, height);

        DrawStickerShape(rect, 11f * scale, rotation, Theme.Acid, 3f, 0f, new Vector2(0f, 4f * scale), fade);
        DrawTextRotated(_fonts.Chip, text, center.X, center.Y, 18f * scale, Raylib.Fade(Theme.Ink, fade), rotation, 0.2f);
    }

    private void DrawOverlay(float now)
    {
        float alpha = OverlayAlpha(now);
        if (_overlayKind == OverlayKind.None || alpha <= 0.001f)
        {
            return;
        }

        DrawRoundedRect(new Rectangle(BoardRect.X, BoardRect.Y + 8f, BoardRect.Width, BoardRect.Height), BoardRadius, 0f, Raylib.Fade(Theme.Ink, 0.9f * alpha));
        DrawRoundedRect(BoardRect, BoardRadius, 0f, Raylib.Fade(Theme.Ink, alpha));
        DrawRoundedRect(InsetRect(BoardRect, 4f), BoardRadius - 4f, 0f, Raylib.Fade(Theme.OverlayPanel, alpha));

        float slide = (1f - alpha) * 14f;
        const float centerX = 300f;

        if (_overlayKind == OverlayKind.Win)
        {
            DrawStar4(76f, 356f + slide, 14f, Raylib.Fade(Theme.Cobalt, alpha), outline: true);
            DrawStar4(528f, 370f + slide, 11f, Raylib.Fade(Theme.Pink, alpha), outline: true);
            DrawStar4(88f, 494f + slide, 9f, Raylib.Fade(Theme.Mint, alpha), outline: true);
            DrawStar4(516f, 506f + slide, 13f, Raylib.Fade(Theme.Acid, alpha), outline: true);

            DrawOverlayTag(centerX, OverlayTagY + slide, "STICKER UNLOCKED!", -3.5f, Theme.Acid, Theme.Ink, alpha);
            DrawTextCentered(_fonts.Display, "YOU WIN!", centerX + 5f, OverlayTitleY + slide + 5f, 92f, Raylib.Fade(Theme.Pink, alpha));
            DrawTextCentered(_fonts.Display, "YOU WIN!", centerX, OverlayTitleY + slide, 92f, Raylib.Fade(Theme.Ink, alpha));
            DrawTextCentered(_fonts.Semi, "2048 COLLECTED - KEEP STACKING!", centerX, OverlaySubtitleY + slide, 23f, Raylib.Fade(Theme.Ink, alpha), 0.4f);

            DrawButton(OffsetRect(OverlayPrimaryRect, slide), "KEEP GOING", primary: true, enabled: true, _overlayPrimaryHover);
            DrawButton(OffsetRect(OverlaySecondaryRect, slide), "NEW GAME", primary: false, enabled: true, _overlaySecondaryHover);
        }
        else
        {
            DrawStar4(84f, 362f + slide, 12f, Raylib.Fade(Theme.Pink, alpha), outline: true);
            DrawStar4(520f, 352f + slide, 10f, Raylib.Fade(Theme.Cobalt, alpha), outline: true);
            DrawStar4(508f, 500f + slide, 12f, Raylib.Fade(Theme.Acid, alpha), outline: true);
            DrawStar4(92f, 492f + slide, 8f, Raylib.Fade(Theme.Mint, alpha), outline: true);

            DrawOverlayTag(centerX, OverlayTagY + slide, "OUT OF MOVES", 3f, Theme.Pink, Theme.Ink, alpha);
            DrawTextCentered(_fonts.Display, "GAME OVER!", centerX + 4f, OverlayTitleY + slide + 4f, 66f, Raylib.Fade(Theme.Pink, alpha));
            DrawTextCentered(_fonts.Display, "GAME OVER!", centerX, OverlayTitleY + slide, 66f, Raylib.Fade(Theme.Ink, alpha));
            string stats = $"FINAL SCORE {_board.Score}  *  BEST {_board.BestScore}";
            DrawTextCentered(_fonts.Semi, stats, centerX, OverlaySubtitleY + slide, 22f, Raylib.Fade(Theme.Ink, alpha), 0.4f);

            DrawButton(OffsetRect(OverlayPrimaryRect, slide), "NEW GAME", primary: true, enabled: true, _overlayPrimaryHover);
            DrawButton(OffsetRect(OverlaySecondaryRect, slide), "UNDO", primary: false, enabled: _board.CanUndo, _overlaySecondaryHover);
        }
    }

    private void DrawOverlayTag(float centerX, float centerY, string text, float rotation, Color fill, Color textColor, float alpha)
    {
        const float fontSize = 18f;
        float width = Raylib.MeasureTextEx(_fonts.Chip, text, fontSize, 0.4f).X + 30f;
        const float height = 34f;
        var rect = new Rectangle(centerX - width / 2f, centerY - height / 2f, width, height);
        DrawStickerShape(rect, 10f, rotation, fill, 3f, 0f, new Vector2(0f, 4f), alpha);
        DrawTextRotated(_fonts.Chip, text, centerX, centerY, fontSize, Raylib.Fade(textColor, alpha), rotation, 0.4f);
    }

    private void DrawParticles()
    {
        foreach (Particle particle in _particles)
        {
            float k = particle.Age / particle.Life;
            if (k >= 1f)
            {
                continue;
            }

            float alpha = k < 0.65f ? 1f : 1f - (k - 0.65f) / 0.35f;
            float size = particle.Size * (1f - 0.35f * k * k);
            Color color = Raylib.Fade(particle.Color, alpha);
            switch (particle.Shape)
            {
                case 0:
                    Raylib.DrawCircleV(particle.Position, size * 0.5f, color);
                    break;
                case 1:
                    Raylib.DrawRectanglePro(
                        new Rectangle(particle.Position.X - size * 0.5f, particle.Position.Y - size * 0.5f, size, size),
                        new Vector2(size * 0.5f, size * 0.5f),
                        particle.Rotation,
                        color);
                    break;
                default:
                    float a0 = particle.Rotation * MathF.PI / 180f;
                    float a1 = a0 + MathF.Tau / 3f;
                    float a2 = a0 + MathF.Tau * 2f / 3f;
                    float radius = size * 0.72f;
                    Vector2 v0 = particle.Position + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
                    Vector2 v1 = particle.Position + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
                    Vector2 v2 = particle.Position + new Vector2(MathF.Cos(a2), MathF.Sin(a2)) * radius;
                    Raylib.DrawTriangle(v0, v1, v2, color);
                    break;
            }
        }
    }

    private float OverlayAlpha(float now)
    {
        if (_overlayKind == OverlayKind.None)
        {
            return 0f;
        }

        float t = Math.Clamp((now - _overlayReadyAt) / OverlayFadeDuration, 0f, 1f);
        return 1f - MathF.Pow(1f - t, 3f);
    }

    // ---------------------------------------------------------------------
    // Geometry & drawing helpers
    // ---------------------------------------------------------------------

    private static Rectangle CellRect(int row, int col, float boardX, float boardY) => new(
        boardX + BoardPadding + col * (CellSize + CellGap),
        boardY + BoardPadding + row * (CellSize + CellGap),
        CellSize,
        CellSize);

    private static Vector2 CellCenter(int row, int col, float boardX, float boardY) => new(
        boardX + BoardPadding + col * (CellSize + CellGap) + CellSize / 2f,
        boardY + BoardPadding + row * (CellSize + CellGap) + CellSize / 2f);

    private static Rectangle InsetRect(Rectangle rect, float inset) =>
        new(rect.X + inset, rect.Y + inset, rect.Width - inset * 2f, rect.Height - inset * 2f);

    private static Rectangle OffsetRect(Rectangle rect, float dy) => new(rect.X, rect.Y + dy, rect.Width, rect.Height);

    private static Vector2 DirectionVector(Direction direction) => direction switch
    {
        Direction.Left => new Vector2(-1f, 0f),
        Direction.Right => new Vector2(1f, 0f),
        Direction.Up => new Vector2(0f, -1f),
        Direction.Down => new Vector2(0f, 1f),
        _ => Vector2.Zero,
    };

    private static Vector2 RotateVector(Vector2 point, float rotationDeg)
    {
        float radians = rotationDeg * (MathF.PI / 180f);
        float cos = MathF.Cos(radians);
        float sin = MathF.Sin(radians);
        return new Vector2(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos);
    }

    private static void DrawRoundedRect(Rectangle rect, float radius, float rotationDeg, Color color)
    {
        float halfW = rect.Width * 0.5f;
        float halfH = rect.Height * 0.5f;
        if (halfW <= 0f || halfH <= 0f)
        {
            return;
        }

        float r = Math.Clamp(radius, 0f, MathF.Min(halfW, halfH));
        float centerX = rect.X + halfW;
        float centerY = rect.Y + halfH;
        float radians = rotationDeg * (MathF.PI / 180f);
        float cos = MathF.Cos(radians);
        float sin = MathF.Sin(radians);
        float cornerX = halfW - r;
        float cornerY = halfH - r;

        Span<Vector2> points = stackalloc Vector2[32];
        int index = 0;
        ReadOnlySpan<(float OffsetX, float OffsetY, float StartAngle)> corners = stackalloc (float, float, float)[]
        {
            (cornerX, -cornerY, -90f),
            (cornerX, cornerY, 0f),
            (-cornerX, cornerY, 90f),
            (-cornerX, -cornerY, 180f),
        };

        foreach ((float offsetX, float offsetY, float startAngle) in corners)
        {
            for (int k = 0; k < 8; k++)
            {
                float angle = (startAngle + 90f * k / 7f) * (MathF.PI / 180f);
                float px = offsetX + r * MathF.Cos(angle);
                float py = offsetY + r * MathF.Sin(angle);
                points[index++] = new Vector2(centerX + px * cos - py * sin, centerY + px * sin + py * cos);
            }
        }

        var center = new Vector2(centerX, centerY);
        for (int i = 0; i < index; i++)
        {
            Raylib.DrawTriangle(center, points[(i + 1) % index], points[i], color);
        }
    }

    private static void DrawStickerShape(Rectangle rect, float radius, float rotation, Color fill, float border, float whiteRing, Vector2 shadowOffset, float alpha = 1f)
    {
        if (shadowOffset.X > 0f || shadowOffset.Y > 0f)
        {
            DrawRoundedRect(
                new Rectangle(rect.X + shadowOffset.X, rect.Y + shadowOffset.Y, rect.Width, rect.Height),
                radius,
                rotation,
                Raylib.Fade(Theme.Ink, 0.9f * alpha));
        }

        DrawRoundedRect(rect, radius, rotation, Raylib.Fade(Theme.Ink, alpha));

        float inset = border;
        if (whiteRing > 0f)
        {
            DrawRoundedRect(InsetRect(rect, inset), MathF.Max(1f, radius - inset), rotation, Raylib.Fade(Theme.White, alpha));
            inset += whiteRing;
        }

        DrawRoundedRect(InsetRect(rect, inset), MathF.Max(1f, radius - inset), rotation, Raylib.Fade(fill, alpha));
    }

    private static void DrawStar4(float centerX, float centerY, float outerRadius, Color color, bool outline = false, float rotationDeg = 0f)
    {
        if (outline)
        {
            DrawStarPolygon(centerX, centerY, outerRadius + 2.5f, Theme.Ink, rotationDeg);
        }

        DrawStarPolygon(centerX, centerY, outerRadius, color, rotationDeg);
    }

    private static void DrawStarPolygon(float centerX, float centerY, float outerRadius, Color color, float rotationDeg)
    {
        Span<Vector2> points = stackalloc Vector2[8];
        for (int i = 0; i < 8; i++)
        {
            float radius = i % 2 == 0 ? outerRadius : outerRadius * 0.36f;
            float angle = (rotationDeg + i * 45f - 90f) * (MathF.PI / 180f);
            points[i] = new Vector2(centerX + MathF.Cos(angle) * radius, centerY + MathF.Sin(angle) * radius);
        }

        var center = new Vector2(centerX, centerY);
        for (int i = 0; i < 8; i++)
        {
            Raylib.DrawTriangle(center, points[(i + 1) % 8], points[i], color);
        }
    }

    private static float Approach(float current, float target, float dt)
    {
        float next = current + (target - current) * (1f - MathF.Exp(-dt * 18f));
        if (MathF.Abs(target - next) < 0.002f)
        {
            return target;
        }

        return next;
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutCubic(float t)
    {
        float u = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - u * u * u;
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static void DrawText(Font font, string text, float x, float y, float fontSize, Color color, float spacing = 0f) =>
        Raylib.DrawTextEx(font, text, new Vector2(x, y), fontSize, spacing, color);

    private static void DrawTextCentered(Font font, string text, float centerX, float centerY, float fontSize, Color color, float spacing = 0f)
    {
        Vector2 measured = Raylib.MeasureTextEx(font, text, fontSize, spacing);
        Raylib.DrawTextEx(
            font,
            text,
            new Vector2(centerX - measured.X / 2f, centerY - fontSize / 2f),
            fontSize,
            spacing,
            color);
    }

    private static void DrawTextRotated(Font font, string text, float centerX, float centerY, float fontSize, Color color, float rotationDeg, float spacing = 0f)
    {
        Vector2 measured = Raylib.MeasureTextEx(font, text, fontSize, spacing);
        Raylib.DrawTextPro(
            font,
            text,
            new Vector2(centerX, centerY),
            new Vector2(measured.X / 2f, fontSize / 2f),
            rotationDeg,
            fontSize,
            spacing,
            color);
    }
}
