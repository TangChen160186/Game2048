# 2048 POP! · C# + Raylib-cs

一个使用 **C# / .NET 11** 与 **Raylib-cs 8.1（raylib 6.0）** 开发的桌面版 2048，视觉上做成了 **贴纸俱乐部 / 独立杂志（zine）** 的样子：
暖色纸张底、粗墨描边、硬偏移阴影、糖果色贴纸方块、旋转标签、顶部滚动字幕条和底部贴纸收集进度条。
规则逻辑与渲染完全分离，带有平滑的滑动/合并/生成动画、撤销、最高分持久化、胜利与失败弹窗、鼠标滑动以及可自由缩放的窗口。

![游戏画面](screenshots/gameplay.png)

| 胜利弹窗 | 失败弹窗 |
| --- | --- |
| ![胜利](screenshots/win.png) | ![失败](screenshots/gameover.png) |

## 功能特性

- **经典 4×4 规则**：每次移动后随机生成一个新方块（90% 为 2，10% 为 4）；每个方块每回合只合并一次，得分等于合并出的方块数值。
- **贴纸俱乐部视觉**：
  - 纸张底纹 + 半色调网点、探出画面的彩色圆形与倾斜贴纸、呼吸闪星；
  - 每个方块都是一张带白色圆环、墨色描边和硬阴影的贴纸，2 → 8192+ 各有专属糖果色；
  - 标题 `2048` 带粉色错位阴影，`POP!` 标签斜贴在字角；`SCORE` / `BEST` 是两张歪着贴的卡片；
  - 顶部墨色滚动字幕条（操作提示循环滚动），底部 `2 → 2K` 贴纸收集进度条，已合成的数值点亮、当前最高值带星标；
  - 2048 方块为墨色底 + 四角酸黄色闪星，并在达成时触发里程碑脉冲光环。
- **细腻的动画与反馈**：
  - 方块滑动（ease-out，滑动中带方向性倾斜）、合并挤压摆动、新方块弹出、非法移动时棋盘朝该方向轻推回弹；
  - 合并时喷出彩纸粒子（数值越大粒子越多），≥128 的合并触发轻微屏幕震动，得分以 `+N` 贴纸从分数卡顶部弹出；
  - 连续得分移动会叠加 `COMBO xN!` 徽章（2.4 秒内继续得分即累计）；
  - 合成 2048 时触发全屏彩纸爆发 + 星星装饰的胜利面板。
- **撤销**：最多可回退 20 步；撤销会恢复棋盘、分数和胜负状态，但不会降低历史最高分。
- **胜利与继续**：首次合成 2048 时弹出 `YOU WIN!` 面板，可选择 `KEEP GOING` 继续挑战更高数字。
- **失败检测**：棋盘填满且没有相邻同值方块时弹出 `GAME OVER!` 结算面板（显示本局分数与最高分），可直接重开或撤销上一步。
- **最高分存档**：自动保存到 `%LOCALAPPDATA%\Game2048\best.txt`。
- **多种操作方式**：方向键 / WASD、鼠标拖动 / 触摸滑动、界面按钮，以及键盘快捷键；按钮带悬停缓动与手形光标。
- **自适应窗口**：以 600×800 逻辑画布渲染到 RenderTexture，再等比缩放并居中（带墨色留白）到任意窗口尺寸；最小尺寸 480×640。
- **字体与图标**：标题与徽章使用 Archivo Black，正文使用 Poppins（均带 mipmap 与三线性过滤）；应用图标（`Assets/icon.png`、`Assets/app.ico`）也采用同一套贴纸语言。

## 运行

### 直接运行发布版（推荐）

双击运行：

```text
dist\Game2048-win-x64\Game2048.exe
```

这是自包含的单文件 Windows x64 版本，不需要预先安装 .NET；`Assets` 文件夹需与 `Game2048.exe` 保持在同一目录。

### 从源码运行

需要 .NET 11 SDK（开发环境为 11.0.101）：

```bash
dotnet run -c Release --project src/Game2048
```

首次运行会自动还原 NuGet 依赖（`Raylib-cs 8.1.0`）。

也可以用 Visual Studio / Rider 直接打开根目录的 `Game2048.sln`（包含 `src\Game2048` 主工程与 `tests\Game2048.Tests` 测试工程），或命令行：

```bash
dotnet build Game2048.sln
dotnet test Game2048.sln
```

### 发布为独立可执行文件

`bin/`、`obj/`、`dist/` 都是构建产物，不纳入版本库；需要独立可执行文件时用下面的命令生成（自包含单文件 Windows x64，不需要预先安装 .NET）：

```bash
dotnet publish src/Game2048/Game2048.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist/Game2048-win-x64
```

生成后双击 `dist\Game2048-win-x64\Game2048.exe` 即可运行；发布命令会自动把 `Assets` 文件夹复制到 exe 同级目录。

## 操作说明

| 操作 | 按键 / 方式 |
| --- | --- |
| 移动方块 | 方向键、`W` `A` `S` `D`（按住可连发），或在棋盘上按住鼠标左键朝目标方向拖动 |
| 撤销一步 | `U`、`Z`、`Backspace`，或点击 `UNDO` 按钮 |
| 重新开始 | `R`，或点击 `NEW GAME` 按钮 |
| 胜利后继续 | `Enter`、`Space`，或点击 `KEEP GOING` |
| 失败后重开 | `Enter`、`Space`，或点击 `NEW GAME` |
| 关闭窗口 | `Esc` 或标题栏关闭按钮 |

> 胜利/失败面板淡入期间，面板上的按钮要等淡入到一定程度后才可点击；顶部的 `NEW GAME` / `UNDO` 始终可用。

## 测试

```bash
dotnet test Game2048.sln
```

共 **39 个** xUnit 测试，全部通过，覆盖：

- 新游戏初始化与生成分布（2/4 比例、空格子、唯一 ID）
- 四个方向的滑动、合并、单回合不重复合并、合并后保持存活方块身份
- 非法移动不改变状态、不生成新方块、不写入撤销栈
- 2048 胜利只触发一次、胜利待确认期间棋盘冻结、继续游戏、胜利后撤销
- 满盘无解判负、满盘但可合并/仍有空格时不算失败、最后一步填满棋盘判负
- 撤销恢复棋盘/分数/生成物/胜负标记、20 步上限、不降低最高分
- 12 组种子 × 250 步随机对局的不变量检查

## 演示模式（QA / 截图用）

```bash
# 1024 + 1024 已就位，按 A 或 ← 即可合成 2048 并查看胜利弹窗
dist\Game2048-win-x64\Game2048.exe --demo win

# 按 A 或 ← 完成最后一步并触发 Game Over 弹窗
dist\Game2048-win-x64\Game2048.exe --demo gameover
```

演示模式不会写入最高分存档。

## 项目结构

```text
2048/
├─ Program.cs                 入口，解析 --demo 参数
├─ Game2048.sln               解决方案（主工程 + 测试工程）
├─ README.md
├─ src/Game2048/               主工程
│  ├─ Game2048.csproj         WinExe 工程（net11.0，Raylib-cs 8.1.0）
│  ├─ Program.cs              入口，解析 --demo 参数
│  ├─ Core/                   纯规则层，无任何渲染依赖
│  │  ├─ GameBoard.cs         棋盘、移动/合并、生成、计分、撤销、胜负判断
│  │  ├─ Direction.cs         移动方向
│  │  ├─ Tile.cs              带唯一 ID 的方块
│  │  ├─ TileMove.cs          单个方块本次移动的起点/终点/是否被吞并
│  │  ├─ MoveResult.cs        一次移动的完整结果（供动画和测试使用）
│  │  └─ BestScoreStore.cs    最高分读写
│  ├─ UI/                     Raylib 渲染与交互
│  │  ├─ GameApp.cs           主循环、输入、布局、贴纸/粒子绘制、动画、弹窗、缩放
│  │  ├─ FontBook.cs          字体加载与 mipmap 处理
│  │  └─ Theme.cs             POP 配色（墨色、纸张、糖果色贴纸、方块色表、彩纸色）
│  └─ Assets/
│     ├─ Fonts/               Archivo Black、Poppins 字体及各自的 OFL 许可
│     ├─ icon.png             窗口图标（贴纸风格）
│     └─ app.ico              exe 图标
├─ tests/Game2048.Tests/      xUnit 测试
└─ screenshots/               README 截图
```

> `bin/`、`obj/`、`dist/` 为构建产物，已在 `.gitignore` 中忽略。

## 实现要点

- **逻辑与表现分离**：`GameBoard` 只维护 `Tile` 引用与规则，不引用 Raylib；`MoveResult.Moves` 记录每个移动前方块的目标格以及是否被合并吞并，渲染层据此做补间动画，动画结束后再切回真实棋盘并播放合并/生成弹跳。
- **自绘贴纸组件**：`GameApp` 不依赖图片素材，圆角矩形/贴纸（阴影 + 墨色描边 + 可选白环 + 填充）、四角星、旋转文字全部用 raylib 基础图元实时绘制；所有贴纸共用同一套 `DrawStickerShape`，因此方块、卡片、按钮、徽章风格统一。
- **动画阶段**：一次有效移动分为「滑动（0.115s）→ 合并挤压/新块弹出（0.17s）→ 结算（连击、里程碑、弹窗）」三段，粒子在滑动结束时按合并数值生成。
- **撤销快照**：每次有效移动前保存棋盘数值、方块 ID、分数、步数、胜负标记与下一个 ID；撤销时完整恢复，因此“胜利后撤销”能正确回到未胜利状态。
- **渲染缩放**：所有界面按 600×800 逻辑坐标绘制到 `RenderTexture2D`，再通过 `DrawTexturePro` 等比缩放并居中到窗口；鼠标坐标会逆向映射回逻辑坐标，因此缩放窗口后按钮、滑动和棋盘点击仍然准确。
- **字体排版**：Archivo Black 用于大标题/徽章/方块数字，Poppins 用于标签与说明；方块数字根据位数选择字号并自动收缩以适配格子。
- **数据位置**：最高分文件为 `%LOCALAPPDATA%\Game2048\best.txt`。

## 字体许可

界面使用两款 SIL Open Font License 1.1 授权的开源字体：

- [Archivo Black](https://fonts.google.com/specimen/Archivo+Black) — 许可全文见 `src/Game2048/Assets/Fonts/OFL-ArchivoBlack.txt`
- [Poppins](https://fonts.google.com/specimen/Poppins) — 许可全文见 `src/Game2048/Assets/Fonts/OFL.txt`
