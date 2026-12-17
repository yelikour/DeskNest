# DeskNest · 桌面伙伴

[![License: MIT](https://img.shields.io/badge/Code-MIT-7c6cf0.svg)](LICENSE)
[![Art: CC0](https://img.shields.io/badge/Art-CC0%201.0-ffc247.svg)](assets/packs/default/LICENSE)
[![Engine](https://img.shields.io/badge/Godot-4.8%20%2B%20C%23-478cbf.svg)](https://godotengine.org)
[![Tests](https://img.shields.io/badge/tests-xUnit%20111%20passing-5fc08b.svg)](tests/DeskNest.Tests)

**[中文](#中文) · [English](#english)**

![站立 / 排排坐 / 角落](docs/screenshots/modes.png)

---

## 中文

DeskNest 是一款开源的 Windows 桌面伙伴：几个小小的角色住在你的桌面上，你打字时它们跟着敲键盘，你摸摸头它们会开心，攒下的金币可以扭蛋换装。全部代码原创，自带美术为原创占位素材（CC0），并以“素材包”的形式组织，方便日后整体替换成更好的美术。

### 功能

- **住在桌面上**：透明置顶悬浮层，只在角色身上可点击，其余区域点击穿透；支持多显示器。
- **三种模式**：**站立**（站在你放的位置，会自己溜达）、**排排坐**（坐在桌前的小电脑旁，跟着你的敲键节奏打字，并显示今日敲键数）、**角落**（安静地从屏幕边缘探出头）。
- **互动**：点头部摸头、点身体戳一戳、按住抚摸、拖动挪位置；右键菜单可以喂零食、换模式、换屏幕、缩放、收起。
- **会成长**：经验与等级（最高 60 级）、好感度、5 项性格数值；角色会随时间和互动产生心情，冒出 16 种“灵感”小事件让你做选择。
- **经济循环**：金币（挂机、敲键掉落、专注计时、离线收益、每日礼物）、宝石、技能点、碎片、零食。
- **扭蛋与合成**：N / R / S / SS 四档，50 抽必出 S、150 抽必出 SS，十连必出 R；三个重复部件合成更高稀有度，多余的可拆成碎片再兑换。
- **换装**：24 个部件槽位 × 4 个配色通道（肤色、发色、瞳色、主色），支持上传自己的 PNG 作为自定义部件。
- **表情与动作**：12 种表情、6 个动作，用宝石 / 技能点解锁。
- **互访**：把伙伴导出成一张“名片”文件发给朋友，对方的伙伴会来你的桌面做客。
- **工作室**：伙伴、换装、扭蛋、合成、衣柜、图鉴、性格、互访、设置，共九个页面。
- **五种语言**：简体中文、繁體中文、English、日本語、한국어。
- **不联网**：整个程序没有任何网络代码。
- **省心**：开机即用的合成背景音乐（不依赖音频文件）、首次启动引导、单实例运行、高 DPI 适配、可选开机自启、日志记录。

![工作室 · 伙伴](docs/screenshots/studio-buddies.jpg)

### 操作

| 操作 | 效果 |
| --- | --- |
| 点一下头部 | 摸摸头（有奖励，每天有上限） |
| 点一下身体 | 戳一戳 |
| 按住头部不动 | 抚摸 |
| 拖动 | 挪位置（站立模式） |
| 右键 | 菜单：喂零食、换模式、移到屏幕、放大缩小、收起、设置、退出 |
| 托盘图标右键 | 全员切换模式、专注计时 25 / 50 分钟、设置、退出 |

### 隐私

“打字同步”会安装一个全局键盘钩子，但它**只记录按键的时间点，以及按键落在键盘左半边还是右半边**；具体按了哪个键从不被保存、从不离开本机。不想要的话可以在设置里关掉。详见 [docs/PRIVACY.md](docs/PRIVACY.md)。

存档位于 `%APPDATA%\DeskNest\save.json`。

### 下载与运行

在 Releases 页面下载 `DeskNest-<版本>-win-x64.zip`（完整版）或 `DeskNest-Demo-<版本>-win-x64.zip`（Demo 版：最多 4 位伙伴、等级上限 12、扭蛋只出 N / R，存档与完整版通用），解压后运行 `DeskNest.exe`。已内嵌 .NET 运行时，无需另装。请保持 `packs` 文件夹和 `DeskNest.exe` 在同一目录。

### 自己构建

需要 **Windows 10/11 x64**、**Godot 4.8 .NET 版**、**.NET 10 SDK**、Python 3.10+（仅构建脚本和素材生成器用到）。

```bash
source tools/dev-env.sh                  # Git Bash：让本会话找得到 Godot 与 dotnet
dotnet build DeskNest.sln -c Debug       # 编译
dotnet test tests/DeskNest.Tests         # 核心逻辑单元测试
"$DESKNEST_GODOT" --path .               # 从源码运行
python tools/build.py --edition all --zip  # 导出完整版与 Demo 版到 build/
```

发布到 Steam / itch.io 的完整流程——构建、商店素材（`tools/store_art.py`）、预告片与截图（`tools/trailer.py`）、上传脚本——见 [docs/RELEASE.md](docs/RELEASE.md)。

详细的环境搭建（含国内镜像）见 [CONTRIBUTING.md](CONTRIBUTING.md)。

### 项目结构

```
core/DeskNest.Core/   纯 C# 游戏逻辑：状态、规则、经济、存档、国际化（不依赖 Godot）
src/App/              程序入口、主题、音效、背景音乐合成
src/Art/              素材包加载（SVG 令牌替换、着色、缓存）
src/Pet/              角色骨架、程序化动画、气泡
src/Overlay/          桌面悬浮层：角色视图、行为、菜单、灵感对话框
src/Studio/           工作室窗口与九个页面
src/Trailer/           预告片模式：舞台、脚本时间线、字幕
src/Platform/         Win32 互操作：窗口样式、键盘钩子、托盘图标、开机自启
assets/packs/default/ 自带素材包（原创占位美术，CC0）
assets/packs/*/       素材包格式见 docs/ASSET_PACK.md
data/inspirations.json灵感事件定义
i18n/                 文案：每个语言一个文件 + i18n/pages/ 下的页面片段
tests/DeskNest.Tests/ xUnit 单元测试
tools/                开发环境脚本、素材生成器、构建、商店素材、预告片、Steam 上传脚本、发布自检
store/                商店文案、素材成品（store/kit）、商店图用的造型定义（looks.json）
assets/branding/      字标（Logo）
docs/                 架构、素材包规范、隐私说明、发布指南
```

### 美术计划

自带的素材是**能用的第一版占位美术**，由脚本确定性生成。我们接下来会和 Gemini、GPT 等模型协作，逐张替换成更好看的素材——格式规范已写好（[docs/ASSET_PACK.md](docs/ASSET_PACK.md) 第 10 节专门讲如何用图像模型产出可直接入库的素材），欢迎美术和 AI 玩家一起参与。

### 许可证

- 代码、文档、翻译：[MIT](LICENSE)
- 自带美术素材：[CC0 1.0](assets/packs/default/LICENSE)

### 声明

DeskNest 是独立项目，与任何其他桌面伙伴软件及其作者均无关联，也不包含来自任何商业作品的素材。详见 [DISCLAIMER.md](DISCLAIMER.md)。

---

## English

DeskNest is an open-source desktop companion for Windows: small characters live on your desktop, type along while you type, enjoy being patted, and earn coins you can spend on capsule-toy outfit pieces. All code is original. The bundled art is an original placeholder set (CC0) organised as a swappable **art pack**, so it can later be replaced wholesale by better art.

### Features

- **Lives on the desktop**: transparent, always-on-top overlay that only catches clicks on the characters and passes everything else through; multi-monitor aware.
- **Three modes**: **Stand** (stays where you put it, wanders a little), **Row** (sits at a tiny laptop and types in rhythm with your keystrokes, with a daily keystroke counter) and **Corner** (peeks in from the screen edge).
- **Interaction**: click the head to pat, the body to poke, press and hold to stroke, drag to move; the right-click menu feeds treats, switches mode, moves to another screen, resizes and hides.
- **Grows up**: experience and levels (up to 60), friendship, five personality stats, moods that follow the clock and your attention, and 16 little "inspiration" events with choices.
- **Economy loop**: coins (idle drip, keystroke drops, focus timer, offline earnings, daily gift), gems, skill points, shards and treats.
- **Capsules and merging**: N / R / S / SS rarities, an S guaranteed within 50 pulls and SS within 150, a ten-pull always has a Rare; three duplicates merge into the next rarity, spares dismantle into shards, shards buy specific pieces.
- **Dress up**: 24 part slots × 4 colour channels (skin, hair, eyes, accent), plus your own PNGs as custom pieces.
- **Expressions and acts**: 12 expressions and 6 acts, unlocked with gems and skill points.
- **Visits**: export a buddy as a "visit card" file; a friend's buddy then drops by your desktop.
- **Studio**: nine pages — buddies, dress up, capsules, merge, wardrobe, collection, personality, visits, settings.
- **Five languages**: 简体中文, 繁體中文, English, 日本語, 한국어.
- **No network**: the program contains no networking code at all.
- **Hassle-free**: synthesised background music (no audio files), a first-run guide, one instance per desktop, high-DPI aware, optional start with Windows, logs.

![Studio · dress up](docs/screenshots/studio-dressup.jpg)

### Controls

| Action | Result |
| --- | --- |
| Click the head | Pat (rewards, daily cap) |
| Click the body | Poke |
| Press and hold on the head | Stroke |
| Drag | Move (stand mode) |
| Right click | Menu: treat, mode, screen, size, hide, settings, quit |
| Tray icon | Switch everyone's mode, start a 25 / 50 minute focus timer, settings, quit |

### Privacy

"Typing sync" installs a global keyboard hook, but it only ever records **when** a key was pressed and **which half of the keyboard** it is on. Which key was pressed is never stored and never leaves the machine, and the feature can be switched off. See [docs/PRIVACY.md](docs/PRIVACY.md).

Saves live in `%APPDATA%\DeskNest\save.json`.

### Download

Grab `DeskNest-<version>-win-x64.zip` (full edition) or `DeskNest-Demo-<version>-win-x64.zip` (demo: 4 buddies, level 12, N / R capsules, save shared with the full edition) from the Releases page, unzip it and run `DeskNest.exe`. The .NET runtime is bundled. Keep the `packs` folder next to the executable.

### Building from source

You need **Windows 10/11 x64**, the **.NET build of Godot 4.8**, the **.NET 10 SDK** and Python 3.10+ (only for the build script and the art generator).

```bash
source tools/dev-env.sh                  # Git Bash: puts this session's Godot and dotnet in reach
dotnet build DeskNest.sln -c Debug       # compile
dotnet test tests/DeskNest.Tests         # unit tests for the game logic
"$DESKNEST_GODOT" --path .               # run from source
python tools/build.py --edition all --zip  # export the full and demo builds into build/
```

The whole road to Steam and itch.io — build, store art (`tools/store_art.py`), trailer and screenshots (`tools/trailer.py`), upload scripts — is in [docs/RELEASE.md](docs/RELEASE.md).

Full setup notes, including mirrors that work from mainland China, are in [CONTRIBUTING.md](CONTRIBUTING.md).

### Project layout

```
core/DeskNest.Core/   pure C# game logic: state, rules, economy, saves, i18n (no Godot dependency)
src/App/              entry point, theme, sound effects, music synthesis
src/Art/              art pack loading (SVG token substitution, tinting, caches)
src/Pet/              character rig, procedural animation, speech bubble
src/Overlay/          the desktop overlay: pet views, behaviour, menus, inspiration dialog
src/Studio/           the studio window and its nine pages
src/Platform/         Win32 interop: window styles, keyboard hook, tray icon, auto start
assets/packs/default/ the bundled art pack (original placeholder art, CC0)
assets/packs/*/       pack format documented in docs/ASSET_PACK.md
data/inspirations.json  inspiration event definitions
i18n/                 strings: one file per language plus page fragments in i18n/pages/
tests/DeskNest.Tests/ xUnit unit tests
tools/                dev environment script, art generator, build, store art, trailer, Steam upload scripts, release check
store/                store copy, the finished store kit (store/kit), outfits used in it (looks.json)
assets/branding/      the wordmark
docs/                 architecture, art pack spec, privacy notes, release runbook
```

### Art plans

The bundled art is a **usable first pass**, generated deterministically by a script. The next step is to replace it piece by piece with better-looking art made in collaboration with image models such as Gemini and GPT. The format is documented in [docs/ASSET_PACK.md](docs/ASSET_PACK.md); its section 10 covers producing shippable pieces with image models. Artists and AI-art tinkerers are welcome.

### Licence

- Code, documentation and translations: [MIT](LICENSE)
- Bundled artwork: [CC0 1.0](assets/packs/default/LICENSE)

### Disclaimer

DeskNest is an independent project. It is not affiliated with, endorsed by or derived from any other desktop-companion software or its authors, and contains no assets taken from any commercial product. See [DISCLAIMER.md](DISCLAIMER.md).
