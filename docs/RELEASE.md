# 发布指南 / Release runbook

把 DeskNest Demo 发到 Steam（以及 itch.io、GitHub Releases）的完整步骤。英文界面名称写在括号里，
以便在 Steamworks 后台对照。所有素材、文案、脚本都在仓库里，按顺序走一遍即可。

> 涉及账号、付费、对外发布（上传构建、提审、推送）的步骤只能由项目所有者本人操作；
> 本指南与脚本只负责把一切准备到“点一下上传”为止。

---

## 0. 一次性准备

| 需要 | 说明 |
| --- | --- |
| Steamworks 合作伙伴账号 | 在 [partner.steamgames.com](https://partner.steamgames.com/) 注册。每个 App 需缴纳一次 **Steam Direct 费用（100 美元）**，满 1,000 美元营收后返还。**Demo 挂在完整版 App 下，不单独收费。** |
| 构建账号 | 一个普通的 Steam 账号，在 Steamworks「用户与权限」（Users & Permissions）里授予 *Edit App Metadata* 和 *Publish App Changes To Steam*。上传构建时 steamcmd 会要密码和 Steam 令牌（Steam Guard）。**改过安全设置后有 3 天冷却期**，所以提前准备好。 |
| Steamworks SDK | [developer.steampowered.com/sdk](https://developer.steampowered.com/sdk) 下载，解压后用到的是 `tools/ContentBuilder/`：`builder/`（里面是 `steamcmd.exe`）、`content/`、`output/`、`scripts/`。先在 `builder/` 里运行一次 `steamcmd.exe` 让它自更新，然后 `exit`。 |
| itch.io（可选） | 账号 + [Butler](https://itch.io/docs/butler/) 命令行工具。 |
| ffmpeg | 仅录制预告片时需要，[ffmpeg.org](https://ffmpeg.org)；`PATH` 里能找到 `ffmpeg` 即可。 |
| Pillow ≥ 10 | 生成商店素材需要（`pip install --upgrade pillow`）。旧版 Pillow 在部分 Windows 字体上会渲染成方块。 |

开发环境（Godot 4.8 .NET、.NET 10 SDK）见 [CONTRIBUTING.md](../CONTRIBUTING.md)；本指南假设已经 `source tools/dev-env.sh`。

## 1. 构建

```bash
dotnet test tests/DeskNest.Tests                 # 逻辑测试全部通过再继续
python tools/build.py --edition all --zip        # build/windows/、build/demo/ 与两个 zip
```

两个版本共用同一份代码，只差导出预设里的 `demo` 特性：

- **完整版** `build/windows/` → `build/DeskNest-<版本>-win-x64.zip`
- **Demo 版** `build/demo/` → `build/DeskNest-Demo-<版本>-win-x64.zip`：最多 4 位伙伴、等级上限 12、扭蛋只出 N / R，工作室顶栏有 DEMO 标记

两者都自带 .NET 运行时，玩家不需要另装任何东西。发版前用导出的 exe 做一遍冒烟测试：

```bash
DESKNEST_USER_DIR=/tmp/dn-smoke timeout 90 build/demo/DeskNest.exe --log-file /tmp/dn-smoke.log -- --smoke-test
grep -a "SMOKE OK" /tmp/dn-smoke.log                 # 应看到 edition=demo
```

构建、商店素材、预告片都生成好之后，上传之前跑一遍发布自检：

```bash
python tools/release_check.py --tests --smoke
```

它逐项核对：版本号在 `project.godot`、`CHANGELOG.md` 和 zip 文件名里一致；两个导出包比所有源码新；
预告片是 H.264 / 1920×1080 / 30 或 60 fps / AAC；每种语言 5–10 张 1080p 截图；商店素材齐全且尺寸合乎
Steam 与 itch.io 的规格；文案中英双语齐全；没有残留的 `override.cfg`；单元测试全过且与 README 徽章上的
数字一致；导出的 Demo 能正常启动并自检通过。`WARN` 不算失败，出现 `FAIL` 时退出码为 1。

## 2. 商店素材

```bash
python tools/store_art.py                 # Demo 版：带 DEMO 标记
python tools/store_art.py --edition full  # 完整版：不带标记
```

产物在 `store/kit/`，尺寸全部按 Steam 官方规格生成：

| 文件 | 尺寸 | 用途 |
| --- | --- | --- |
| `<edition>/header-capsule.png` | 920×430 | 商店页头部胶囊图 |
| `<edition>/small-capsule.png` | 462×174 | 列表/搜索里的小胶囊图 |
| `<edition>/main-capsule.png` | 1232×706 | 主胶囊图 |
| `<edition>/vertical-capsule.png` | 748×896 | 竖版胶囊图 |
| `<edition>/library-capsule.png` | 600×900 | Steam 库里的胶囊图（必须含 Logo） |
| `<edition>/client-icon.ico` | 最大 256×256 | 客户端图标（含 16–256 共 7 个尺寸） |
| `<edition>/client-icon.png` | 512×512 | 同一图标的 PNG 版 |
| `<edition>/community-icon.jpg` | 184×184 | 社区图标 |
| `<edition>/page-background.png` | 1438×810 | 商店页背景（可选） |
| `<edition>/itch-cover.png` | 630×500 | itch.io 封面 |
| `common/library-header.png` | 920×430 | 库的头部图 |
| `common/library-hero.png` | 3840×1240 | 库的 Hero 大图（无文字，中间留白给 Logo） |
| `common/logo.png`、`logo-white.png` | 1280×720 透明 | 库的 Logo |

角色是游戏用同一套 SVG 部件以 4 倍分辨率现渲的（`--render-looks`，造型定义在 `store/looks.json`），
所以商店图永远和实际游戏一致。胶囊图上只有游戏名与 DEMO 标记，没有评分、折扣或“加入愿望单”之类的
行动号召——这是 Steam 素材规则的要求。

## 3. 预告片与截图

```bash
python tools/trailer.py            # 两种语言各一条 1080p30 的 MP4，外加商店截图
python tools/trailer.py --edition full   # 完整版（没有 DEMO 标记）
```

- 预告片：`build/trailer/en/DeskNest-trailer-en.mp4`、`build/trailer/zh-CN/DeskNest-trailer-zh-CN.mp4`
  （H.264 High / AAC，1920×1080，30 fps，56 秒，画面与配乐逐帧确定、每次录制完全相同）。
- 截图：`store/kit/screenshots/<语言>/01-…png` 到 `07-…png`，1920×1080，直接来自同一段脚本。

录制时 Godot 会开一个 1920×1080 的置顶窗口约两分钟，请挑个不打扰的时候。画面里的“桌面”是预告片
专用的绘制舞台（`--trailer` 模式），界面、角色、对白都是游戏本身渲染的。

## 4. Steamworks：建立完整版

Steam 要求先有完整版 App（并且商店页可见），才能给它挂 Demo。

1. **Steamworks → Apps → Add New App**。类型选 *Game*，名称 `DeskNest`。记下 **App ID**。
2. **General Installation Settings（常规安装设置）**：添加启动项 *Launch DeskNest*，可执行文件名填 `DeskNest.exe`。
3. **Depots（仓库）**：新建 *Base Content* 仓库，语言 [All languages]，系统 [All OSes]。记下 **Depot ID**。
4. **Installation → General**：默认安装目录 `DeskNest`；**不需要** .NET 运行时或 Visual C++ 运行库（已内嵌）。
5. **Steam Cloud（云存储）**：勾选 *Enable Steam Cloud*，方式选 *Steam Auto-Cloud*，添加一条路径：
   Root = `WinAppDataRoaming`，Subdirectory = `DeskNest`，Pattern = `save.json`；
   再加一条 Pattern = `custom-parts/*.png`（玩家自己导入的部件）。
6. **Store Page（商店页面）**：新建并填写“即将推出”（coming soon）页面：
   - 文案：`store/copy/steam-full.md`
   - 素材：`store/kit/full/*` 与 `store/kit/common/*`，截图 `store/kit/screenshots/<语言>/`
   - 语言：五种（界面），系统需求见文案末尾
   - 内容调查（Content Survey）与隐私政策：按 `store/copy/steam-demo.md` 的说明填写
7. 把商店页设为 **Coming Soon** 并发布（愿望单从此可用）。此时还不需要上传完整版的构建。

## 5. 给完整版挂 Demo

1. 在完整版 App 首页点 **All associated packages, DLC, demos and tools → Add Demo**。Demo 会得到**自己的 App ID**，并有自己的发布清单与配置。
2. 在 Demo 的 App Admin 里：
   - **General Application Settings**：App 类型确认为 *Demo*，填入完整版的 App ID。
   - **Launch Options**：启动项 *Launch DeskNest Demo*，可执行文件 `DeskNest.exe`。
   - **Depots**：新建 *Demo Content* 仓库，记下 **Depot ID**；把仓库加进 *Developer Comp* 之类的包并发布。
   - **Steam Cloud**：开启 Auto-Cloud，路径与完整版相同；在 *Shared cloud APP ID* 里填**完整版的 App ID**，
     这样 Demo 的存档就是完整版的存档，玩家买了完整版后无缝继续。
3. **商店页**：Demo 需要自己的页面（也可以选择不单独建页，只在完整版页面显示按钮）：
   - 文案：`store/copy/steam-demo.md`（必须写明 Demo 包含什么）
   - 素材：`store/kit/demo/*`（都带 DEMO 标记）+ `store/kit/common/*`
   - 截图：至少 5 张 `store/kit/screenshots/<语言>/`
   - 预告片：`build/trailer/<语言>/DeskNest-trailer-<语言>.mp4`
   - 内容调查：按 Demo 的实际内容填写

## 6. 上传构建

```bash
python tools/steam/prepare.py --edition demo --app <Demo App ID> --depot <Demo Depot ID>
```

它会把 `build/demo/` 复制成 Content Builder 的布局（`build/steam/demo/content`），写好
`app_build.vdf` 与 `depot_build.vdf`，并打印要运行的命令：

```
<SDK>\tools\ContentBuilder\builder\steamcmd.exe +login <构建账号> +run_app_build "G:/…/build/steam/demo/app_build.vdf" +quit
```

脚本里排除了 `*.pdb` 和 `*.log`。上传完成后：

1. 打开 `https://partner.steamgames.com/apps/builds/<Demo App ID>`，把这个构建 **Set Live** 到 `default` 分支
   （`SetLive` 只对测试分支自动生效，正式分支要手动点）。
2. 用完整版的 `--edition full --app <完整版 App ID> --depot <完整版 Depot ID>` 重复一遍（完整版发售前再传即可）。

## 7. 提审与发布 Demo

1. 在 Demo 的 App 首页逐项完成 **Release Checklist**（商店素材、内容调查、财务信息、税务信息、支持联系方式等）。
2. 两项审核都要通过：**商店页面审核**与 **应用审核（App Review）**，通常各需数个工作日。
3. 通过后点 **Release Demo…** 发布。注意：**发布 Demo 后要手动重新发布完整版的商店页**，完整版页面上才会出现“获取 Demo”按钮
   （可在 *Edit Store Page → Special Settings → Associated Demos* 调整按钮位置）。
4. 在自己的 Steam 客户端里实际安装一次 Demo，确认能启动、存档在 `%APPDATA%\DeskNest\save.json`、云同步图标出现。

## 8. itch.io（可选）

1. 新建项目：标题 `DeskNest Demo`，Kind = *Downloadable*，Classification 按需（下载类工具/游戏）。
2. 上传：

   ```bash
   butler push build/demo <你的账号>/desknest-demo:windows-demo
   ```

3. 封面用 `store/kit/demo/itch-cover.png`，简介与正文用 `store/copy/itch-demo.md`，截图同上。

## 9. GitHub Release 与仓库

1. 更新 `CHANGELOG.md`、`README.md`（版本号、测试数）与 `project.godot` 里的 `config/version`，
   然后 `python tools/release_check.py --tests` 全部通过再往下走。
2. 提交并打标签（例如 `v0.2.0`），把 `build/*.zip`、预告片和校验值附在 Release 里。
   开源协议：代码 MIT、自带美术 CC0。
3. 推送与发布 Release 是对外动作，请由项目所有者确认后再执行。命令如下（GitHub CLI 已登录，
   `gh auth status` 可确认；`<版本>` 换成实际版本号）：

   ```bash
   # 仅首次：在 GitHub 上建公开仓库并关联到本地。仓库里没有 remote 时才需要这一步。
   gh repo create DeskNest --public --source . --remote origin --description "Open-source desktop companions for Windows"

   git add -A && git commit -m "DeskNest <版本>: <一句话说明>"
   git tag -a v<版本> -m "DeskNest <版本>"
   git push -u origin main --tags

   # Release 说明取变更日志最上面一节；附件是两个 zip、两条预告片和校验值（只写文件名，下载后可直接校验）
   awk '/^## /{n++} n==1' CHANGELOG.md > build/release-notes.md
   (cd build && sha256sum DeskNest-*.zip > SHA256SUMS.txt)
   gh release create v<版本> build/DeskNest-*.zip build/trailer/*/DeskNest-trailer-*.mp4 build/SHA256SUMS.txt \
       --title "DeskNest <版本>" --notes-file build/release-notes.md
   ```

4. 推送后 GitHub Actions 会自动构建并跑单元测试（`.github/workflows/ci.yml`）；README 的测试徽章
   数字要与 `python tools/release_check.py --tests` 报出的一致。

## 10. 发布后检查

- [ ] 全新 Windows 账号（或干净虚拟机）解压 zip 即可运行，无需联网、无需安装 .NET
- [ ] 首次启动出现欢迎卡片，“知道了”之后不再出现
- [ ] 第二次启动不会再开一份（提示“已经在运行”）
- [ ] 托盘图标、右键菜单、退出确认正常
- [ ] 150% 缩放的笔记本上界面与角色大小正常
- [ ] Demo 版工作室顶栏显示 DEMO，第 5 位伙伴被拒绝（提示 Demo 上限）
- [ ] 日志在 `%APPDATA%\DeskNest\logs\`，存档在 `%APPDATA%\DeskNest\save.json`

### 常见问题

- **“Windows 已保护你的电脑”**：可执行文件没有代码签名。选择 *更多信息 → 仍要运行*。想消除提示需要购买代码签名证书并在构建后签名。
- **杀毒软件误报**：程序包含全局键盘钩子（只记时间点和左右半边）和置顶透明窗口，这两点常触发启发式规则。`docs/PRIVACY.md` 有完整说明，可以直接提供给玩家。
- **全屏独占的游戏里看不到伙伴**：置顶窗口在全屏独占模式下会被遮住；把游戏设为“无边框窗口”即可。
- **玩家换了高分屏后界面太小/太大**：界面随显示器缩放（125%、150%…）自动放大；如果玩家用自定义缩放且 Windows 报告为 100%，界面就是 100%。
