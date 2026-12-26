# super-sausage-roller

[中文](#中文说明) | [English](#english)

---

## 中文说明

一个面向 AI Agent 与人类玩家的 **《史蒂夫的烤肠卷》（Stephen's Sausage Roll）** 进程内观察与连续输入 Mod。通过轻量的文本局面序列化与批量方向输入，让 Agent 在不依赖高频截图、不模拟系统按键、不破坏游戏公平边界的前提下，**后台无焦点**亲自思考并游玩关卡。

### 核心特性

- **后台无焦点进程内控制**：开启 `Application.runInBackground = true`，直接对接游戏原有输入/撤销/重开逻辑，不模拟键盘按键；玩家聚焦窗口按方向键、`Esc`、`Z`、`R` 时立即打断队列。
- **地图与增量观察**：用固定世界坐标叠加地形、高度和实体。支持局部剖面、烤制事件、可动积木和大地图入口导航。
- **公平游玩**：显示香肠两段的上下表面烤制状态。沉水未解锁岛屿不展示，不提供求解或路线生成。
- **批量移动与精确回执**：一次提交 1–128 步方向，遇到受阻（`blocked`）、失败（`lost`）、通关（`won`）、切关（`transition`）或手动接管时立即停队，并返回精确可撤销步数。
- **按需进程内截图**：默认存到仓库根目录的 `screenshots/`，PNG 和 JPG 合计保留最近 50 张。指定 `-Out` 的图片不计入上限，也不会自动删除。若自定义文件名与默认命名格式相同且位于该目录，脚本会创建同名 `.keep` 标记，请保留它。
- **Steam 自动探测与无损还原**：自动从 Steam 注册表与库配置定位游戏目录，首次安装备份原版 `Assembly-CSharp.dll.orig`，支持一键还原。

### 目录结构

```text
.
├── scripts/                 # 构建、安装与游戏控制 PowerShell 脚本
│   ├── build.ps1            # 编译 Mod 并安装补丁（支持 -Restore / -Copy）
│   ├── observe.ps1          # 文本局面观察（支持大地图 -Radius）
│   ├── move.ps1             # 批量方向输入（支持 -Observe）
│   ├── undo.ps1             # 精确撤销 N 步
│   ├── restart.ps1          # 重开当前关卡
│   └── screenshot.ps1       # 按需进程内截图
├── src/                     # C# Mod 源码（RollInput / Observe / MapView / Screenshot）
├── tests/                   # 离线单元测试
├── skills/                  # Agent 技能模板（sausage-roll）
├── LICENSE                  # MIT License
└── README.md
```

> 本地运行时产生的 `.tmp/`、`.trash/`、`.worktrees/`、个人 Agent 配置 `.agents/`、`AGENTS.md`、内部开发记录 `docs/` 以及游玩笔记 `tips/` 均已加入 `.gitignore`。

### 环境要求

- Windows + PowerShell 5.1 或 PowerShell 7+
- .NET Framework 3.5（使用系统自带 `csc.exe`）
- Steam 正版 *Stephen's Sausage Roll*（v1.0.8，构建脚本会自动校验原版 `Assembly-CSharp.dll` SHA-256；首次构建会自动下载并校验 Mono.Cecil 0.11.5）

### 快速开始

1. **关闭游戏并安装补丁**（从仓库根目录执行）：

   ```powershell
   ./scripts/build.ps1
   ```

   如需手动指定游戏目录，可传 `-Game "<游戏目录>"`；如需保留 Steam 原版而在 `.tmp/` 下生成独立副本测试，可加 `-Copy`。

   安装和还原只接受已知的原版或补丁 DLL。遇到未知版本时会停止，即使存在旧备份也不会覆盖。

2. **运行离线测试**（可选）。测试直接编译当前源码。未安装补丁时可用 `-Game "<游戏目录>"` 指定 Unity 依赖的来源。

   ```powershell
   ./tests/run.ps1
   ```

3. **从 Steam 启动游戏**，进入任意存档后即可在终端中观察与操作：

   ```powershell
   ./scripts/observe.ps1                  # 观察当前关卡或大地图（大地图默认半径 12）
   ./scripts/observe.ps1 -Radius 20       # 调整大地图观察半径（4..64）
   ./scripts/observe.ps1 -Full            # 分列地形、高度和详细实体
   ./scripts/observe.ps1 -SliceY -13      # 固定 y 查看剖面，也可用 -SliceX
   ./scripts/observe.ps1 -Delta           # 从上次紧凑地图或增量继续
   ./scripts/move.ps1 RDL -Map            # 移动后强制返回紧凑全图
   ./scripts/move.ps1 UURRDDL -Observe    # 批量移动并立即回显局面
   ./scripts/undo.ps1 3 -Observe          # 撤销 3 步并回显局面
   ./scripts/restart.ps1 -Observe         # 重开当前关卡
   ./scripts/screenshot.ps1               # 后台截取当前画面并输出图片路径
   ```

   脚本收到正常回执后自动清理本次请求和回执。受阻、落水和手动接管属于正常结果。截图成功移出后才清理，超时或报错时保留文件。清理警告不代表动作失败，请勿据此重复发送。

   撤销仅统计撤销栈实际缩短的操作。遇到 `limit` 停止，`unknown` 表示最后一次操作无法确认，请重新观察。

4. **还原游戏原版**（关闭游戏后执行）：

   ```powershell
   ./scripts/build.ps1 -Restore
   ```

   也可随时通过 Steam「验证游戏文件的完整性」恢复原版。

### 读图与增量

世界坐标向右 x 增大，向下 y 增大。平地共用表头高度，多层格直接标高度。例如 `#12P` 表示玩家所在列的地面高度为 12，实体实际高度以坐标为准。`G` 是烤架，`L` 是梯子，`X` 是障碍，`.` 是水，`F` 是叉子。`*` 提示查看下方的重叠结构。剖面只列有内容的高度行。

`S3 (-15,-13,-1)R rr/cc` 表示香肠从该点向右占两格，上面两段生、下面两段熟。横向从左到右，纵向从上到下，`r/c/b` 分别表示生、熟、焦。编号用于同一关卡观察期间跟踪香肠。

关卡内 `move -Observe` 和 `undo -Observe` 优先返回有变化的实体。`delta` 指向上次版本，`rev` 为本次版本。首次观察、版本不符、地形变化、场景切换或增量过长会重新发图。大地图返回裁剪图。详细模式与剖面不作为增量基准。换会话或手动接管后请先运行 `observe.ps1`。

移动后首次观察附上最近一批的烤制事件。例如 `3 S3 (-15,-13,-1) bottom raw>cooked` 表示第 3 次方向输入后该段底面由生变熟。单纯翻滚不会触发。事件按相邻输入之间的表面变化记录，重开和切关会清空，建议每批都加 `-Observe`。

### 在 Agent 中使用技能

仓库在 [`skills/sausage-roll/SKILL.md`](skills/sausage-roll/SKILL.md) 中维护了游玩技能模板（仅包含基础机制、工具用法与防长考拆步规范）。如需在本机 Agent 中启用，可将该目录复制或软链接到 `.agents/skills/sausage-roll/`（`.agents/` 已在 `.gitignore` 中忽略）。游玩中发现的新机关与心得可记录在本地 `tips/` 目录下。

---

## English

An in-process observation and continuous-input mod for **Stephen's Sausage Roll**, designed for AI agents and players to inspect puzzles as lightweight text and send batched moves **in the background without window focus**, while strictly preserving fair-play rules.

### Features

- **Unfocused In-Process Control**: Enables `Application.runInBackground = true` and invokes the game's native input/undo/restart logic directly—no synthetic OS keystrokes. Focusing the game window and pressing directional keys, `Esc`, `Z`, or `R` immediately interrupts the queued moves.
- **Plain-Text State Observation**: Outputs fixed integer world coordinates for terrain grids, multi-layer height maps, overhangs, movable blocks, player/fork state, plus cropped overworld navigation (`E1`/`E2`, `levels:`, `nearby_open`, `briefing:`).
- **Fair play**: Shows both top and bottom cooking states for each segment. Locked underwater islands remain hidden. No solver or pathfinding is included.
- **Batched Moves with Exact Receipts**: Submits 1–128 directions at once and stops immediately on `blocked`, `lost`, `won`, `transition`, or manual takeover, reporting the exact undo count.
- **On-Demand In-Process Screenshots**: Keeps the latest 50 automatic PNG/JPG captures combined in `screenshots/`. Explicit `-Out` files are exempt. Keep the adjacent `.keep` marker if a custom path matches the automatic naming pattern in this directory.
- **Automatic Steam Detection & Safe Restore**: Auto-detects the Steam installation via registry and `libraryfolders.vdf`, backs up vanilla `Assembly-CSharp.dll` to `Assembly-CSharp.dll.orig`, and supports one-command restore.

### Repository Layout

```text
.
├── scripts/                 # PowerShell build, install, and control scripts
│   ├── build.ps1            # Build & patch the game (supports -Restore / -Copy)
│   ├── observe.ps1          # Text state observation (supports -Radius on overworld)
│   ├── move.ps1             # Batched directional input (supports -Observe)
│   ├── undo.ps1             # Undo N moves
│   ├── restart.ps1          # Restart current level
│   └── screenshot.ps1       # On-demand in-process screenshot
├── src/                     # C# mod sources (RollInput / Observe / Screenshot)
├── tests/                   # Offline unit tests
├── skills/                  # Agent skill template (sausage-roll)
├── LICENSE                  # MIT License
└── README.md
```

> Runtime artifacts (`.tmp/`, `.trash/`, `.worktrees/`), local agent config (`.agents/`, `AGENTS.md`), internal notes (`docs/`), and personal gameplay notes (`tips/`) are git-ignored.

### Requirements

- Windows with PowerShell 5.1 or PowerShell 7+
- .NET Framework 3.5 (`csc.exe`)
- Steam version of *Stephen's Sausage Roll* (v1.0.8; `build.ps1` verifies the vanilla `Assembly-CSharp.dll` SHA-256 and automatically downloads & verifies Mono.Cecil 0.11.5 on first build)

### Quick Start

1. **Close the game and install the patch** (from repo root):

   ```powershell
   ./scripts/build.ps1
   ```

   Pass `-Game "<path>"` to override the game directory, or `-Copy` to patch an isolated copy under `.tmp/` instead of the Steam install.

   Installation and restore reject unknown game assemblies even if an older backup exists.

2. **Run offline tests** (optional). Tests compile the current source. Use `-Game "<path>"` to locate Unity dependencies without installing the patch.

   ```powershell
   ./tests/run.ps1
   ```

3. **Launch the game from Steam**, load any save, and control it from PowerShell:

   ```powershell
   ./scripts/observe.ps1                  # Observe current level or overworld
   ./scripts/observe.ps1 -Radius 20       # Adjust overworld crop radius (4..64)
   ./scripts/observe.ps1 -Full            # Separate terrain, heights and entity details
   ./scripts/observe.ps1 -SliceX -15      # Sparse vertical slice at x=-15 (also -SliceY)
   ./scripts/observe.ps1 -Delta           # Changes since the last compact view
   ./scripts/move.ps1 RDL -Map            # Force a fresh compact map after movement
   ./scripts/move.ps1 UURRDDL -Observe    # Send batched moves and observe result
   ./scripts/undo.ps1 3 -Observe          # Undo 3 moves and observe
   ./scripts/restart.ps1 -Observe         # Restart current level
   ./scripts/screenshot.ps1               # Capture current frame to screenshots/
   ```

   Scripts remove their own request and receipt after a normal response, including blocked moves, losses and manual takeover. Screenshots must be saved first. Errors and timeouts retain diagnostics. A cleanup warning alone does not warrant repeating a move.

   Undo counts only operations that shrink the undo stack. It stops at `limit`. If the last operation cannot be verified, the reply ends in `unknown`. Observe again before proceeding.

4. **Restore vanilla files** (with the game closed):

   ```powershell
   ./scripts/build.ps1 -Restore
   ```

   You can also verify integrity of game files in Steam at any time.

### Reading a compact map

`#12P` overlays the player on a column with surface height 12. Check entity coordinates for actual height. `S3 (-15,-13,-1)R rr/cc` spans two cells to the right, raw on top and cooked underneath. Read segments left to right or top to bottom. Codes are raw, cooked and burnt (`r/c/b`).

In levels, `move -Observe` and `undo -Observe` request changes against the last revision. Missing or mismatched revisions, terrain changes and long deltas trigger a fresh map. Start a new session with `observe.ps1`. The first observation after a batch includes cooking changes by input number and location. Rolling alone does not count. Observe each batch before another move, restart or scene change.

### Using the Agent Skill

A minimal gameplay skill template is maintained in [`skills/sausage-roll/SKILL.md`](skills/sausage-roll/SKILL.md) (covering only core rules, CLI usage, and anti-overthinking pacing). To activate it in your local agent setup, copy or symlink `skills/sausage-roll` into `.agents/skills/sausage-roll/`. Any newly discovered mechanics or gameplay notes can be recorded locally under `tips/`.

## License

This project is licensed under the [MIT License](LICENSE).
