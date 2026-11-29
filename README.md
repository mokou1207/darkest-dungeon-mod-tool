# 暗黑地牢 Mod 管理器 · Darkest Dungeon Mod Tool

> 面向《暗黑地牢》（Darkest Dungeon）的**非官方** Mod 列表 / 加载顺序管理器。  
> 安全编辑 `persist.game.json` 的 DSON 二进制存档，支持分类管理、拖拽排序、预设、备份恢复、全屏与高 DPI。
>
> 本工具基于 Steam 创意工坊作品 **《Darkest Dungeon 存档Mod设置工具》**（作者：Yhank）的使用体验与功能需求改进而来：  
> <https://steamcommunity.com/sharedfiles/filedetails/?id=3299665711>  
> v2 是独立重写的开源实现，未包含原工具的代码或二进制文件。
>
> GitHub 仓库：<https://github.com/mokou1207/darkest-dungeon-mod-tool>

![界面预览](docs/images/preview.png)

<p align="center">
  <a href="https://github.com/mokou1207/darkest-dungeon-mod-tool/actions/workflows/build.yml"><img alt="build" src="https://github.com/mokou1207/darkest-dungeon-mod-tool/actions/workflows/build.yml/badge.svg" /></a>
  <a href="https://www.deepseek.com"><img alt="made with DeepSeek" src="https://img.shields.io/badge/made%20with-DeepSeek-4D6BFE" /></a>
  <img alt=".NET" src="https://img.shields.io/badge/.NET-8.0-512BD4" />
  <img alt="Platform" src="https://img.shields.io/badge/Windows-10%2F11%20x64-0078D4" />
  <img alt="Version" src="https://img.shields.io/badge/version-2.1.4-C9A15B" />
  <img alt="License" src="https://img.shields.io/badge/license-MIT-green" />
</p>

---

## 简介

暗黑地牢的 Mod 加载顺序保存在存档文件 `persist.game.json` 中。这个文件实际是 **DSON 二进制格式**（不是 JSON），直接手改很容易损坏存档。

本工具用 .NET 8 + WPF 重写，提供：

- 可视化编辑 Mod 加载顺序，写入前自动备份、写入后重读校验；
- 按分类整理 Mod（Boss 强化、汉化、修复、功能、人物、怪物、区域、皮肤、美化……）；
- 分类可新建 / 重命名 / 删除 / 展开收起 / 上下移动，分类顺序即游戏加载顺序；
- 拖拽排序带**插入位置指示线**，跨分类移动；
- 预设管理、备份管理、Steam / 游戏 / 存档目录自动识别；
- 深色 / 浅色主题、全屏（F11）、高 DPI、窗口状态记忆。

界面语言为简体中文。

---

## 功能

### 存档 Mod 管理
- 读取 / 修改 / 保存 `applied_ugcs_1_0` Mod 列表；
- 保留存档中所有未知字段、标志位与结构顺序；
- 写入前自检、可选自动备份、写入后重新解析校验；
- 缺失 Mod 会保留在列表中并标记，不会静默丢失；
- 支持多选添加 / 移除、上移 / 下移。

### 分类管理（v2.1）
- 默认 14 个分类（按社区常用《MOD 排序参考（由上至下）》）；
- 每个分类可单独展开 / 收起，也可一键全部展开 / 收起；
- 新建、重命名、删除分类；删除分类时 Mod 自动进入“未分类”；
- 拖拽 Mod 到分类标题即可归类；右键“移动到分类”支持多选；
- 分类标题显示金色 **第 N 类** 标签，与 Mod 的加载序号明确区分；
- 分类顺序从上到下就是写入存档的加载顺序。

![分类说明 Tooltip](docs/images/category-tooltip.png)

### 拖拽排序
- 拖到两行之间时显示金色插入线（两端带圆点）；
- 行间空隙、分类标题、列表空白区域都能正确解析目标位置；
- 拖到另一分类中的 Mod 可直接跨分类移动；
- 按 Esc 或拖出列表会取消并隐藏指示线。

![拖拽插入指示线](docs/images/drag-indicator.png)

### 存档备份 / 预设备份
- 写入前自动备份（默认开启）；
- 备份列表可视化：恢复、删除、清理、保留天数设置；
- 恢复前自动再备份；
- 兼容旧版 `Preset.json`、`PresetModList.json`、`SaveBak/*.zip`。

### 其它
- 一键启动游戏、打开游戏 / 存档 / Mod 目录、跳转 Steam 创意工坊；
- DLC 状态芯片、Mod 数量、缺失统计；
- 单实例运行、错误日志、明暗主题、F11 全屏、窗口位置记忆。

---

## 下载与运行

1. 打开仓库的 **Releases** 页面，下载最新的 `DarkestDungeonModTool-v*-win-x64.zip`；
2. 解压到任意目录（**不要**覆盖游戏文件）；
3. 安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（x64）；
4. 运行 `DarkestDungeonModTool.exe`。

> 工具数据保存在 exe 同目录的 `CustomData/`、`Logs/`、`SaveBak/` 中，便携使用、卸载时直接删除目录即可。

系统要求：

- Windows 10 / 11 x64
- .NET 8 Desktop Runtime（x64）
- 已安装《暗黑地牢》Steam 版（用于自动识别游戏与创意工坊目录）

---

## 快速开始

1. 首次启动会自动尝试识别 Steam、游戏、创意工坊、存档目录；识别失败可在「设置路径」中手动选择。
2. 左侧选择要修改的存档。
3. 中间「可选 Mod」双击 / 点击「添加所选」加入右侧列表；右侧列表的顺序就是游戏加载顺序。
4. 需要分类时，把 Mod 拖到对应分类标题，或右键「移动到分类」。
5. 点击右上角「保存修改」写入存档。写入前会自动备份，建议先退出游戏。
6. 不想写入时，直接关闭并放弃修改即可，存档不会被改动。

> ⚠️ 修改存档前请先退出游戏；工具不会替你退出游戏。  
> ⚠️ 首次使用请先自行备份存档，或在工具内使用「备份管理」。

---

## 分类与加载顺序

分类从上到下展开后写入存档，例如：

```
第1类 Boss 强化      → 其中的 Mod 先写入
第2类 汉化类
第3类 修复类
...
第14类 未分类        → 最后写入
```

- 分类上移 / 下移会改变游戏加载顺序；
- 分类内的 Mod 可用拖拽、上移、下移调整；
- “未分类”固定在最后，不能删除；
- 删除分类不会删除 Mod，只会把它们放回“未分类”。

分类配置保存在 `CustomData/mod-categories.json`，不会写入游戏存档，也不影响旧版工具读取。

---

## 存档安全说明

`persist.game.json` 是 **DSON 二进制文件**，不是 JSON。工具内置独立的 DSON 解析 / 序列化引擎：

- 完整解析 DSON 头部、Meta1 / Meta2 索引、名称哈希、字段标志位；
- 只修改 `base_root.applied_ugcs_1_0`；
- 对其余节点按原始顺序与标志位写回，保留未知字段；
- 写入前执行结构自检；写入使用临时文件 + 原子替换；
- 写入后立即重新读取并比对 Mod 列表；
- 默认在写入前创建 zip 备份。

已在真实 130+ Mod 存档上验证：解析 → 序列化逐字节一致；写入后除 Mod 列表外整棵树逐字段一致。

---

## 从源码构建

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
git clone https://github.com/mokou1207/darkest-dungeon-mod-tool.git
cd darkest-dungeon-mod-tool

dotnet build DarkestDungeonModTool.sln -c Release
dotnet run --project tests/CoreTests/CoreTests.csproj -c Release

# 生成单文件 exe + zip 到 artifacts/
powershell -ExecutionPolicy Bypass -File scripts/publish.ps1
```

生成结果：

```
artifacts/
  DarkestDungeonModTool.exe
  DarkestDungeonModTool-v2.1.4-win-x64.zip
  SHA256SUMS.txt
```

发布为框架依赖单文件 exe（约 0.6 MB），需要目标机器安装 .NET 8 Desktop Runtime。

### 运行测试

`tests/CoreTests` 默认运行分类 / 预设等纯逻辑测试。存档与备份相关集成测试需要指定一个真实的 DSON 存档副本：

```powershell
$env:DDMODTOOL_TEST_SAVE = "D:\path\to\persist.game.json"
# 可选：读取旧版预设文件
$env:DDMODTOOL_TEST_PRESETS = "D:\path\to\PresetModList.json"
dotnet run --project tests/CoreTests/CoreTests.csproj -c Release
```

未设置 `DDMODTOOL_TEST_SAVE` 时，存档集成测试会以 `SKIP` 跳过，测试进程仍返回成功（适合 CI）。

---

## 项目结构

```
src/
  DarkestDungeonModTool.Core/    # DSON、存档读写、扫描、备份、预设、分类（net8.0）
  DarkestDungeonModTool.App/     # WPF 界面（net8.0-windows）
tests/
  CoreTests/                     # 无第三方测试框架的控制台测试
docs/
  功能分析报告.md                 # 原版工具分析 + v2 重写与测试记录
  images/                        # 截图
scripts/
  build.ps1
  publish.ps1
.github/workflows/build.yml      # Windows CI 构建 / 测试 / tag 发布
```

数据文件（运行时生成，不随仓库提交）：

| 文件 | 说明 |
|---|---|
| `CustomData/Preset.json` | 游戏 / 创意工坊 / 存档路径（旧版格式） |
| `CustomData/PresetModList.json` | 预设列表（旧版格式） |
| `CustomData/settings.json` | 界面设置（主题、窗口、备份策略） |
| `CustomData/mod-categories.json` | 分类定义与 Mod 归类映射 |
| `CustomData/backup-index.json` | 备份索引 |
| `SaveBak/*.zip` | 存档备份 |

---

## 兼容性

- 存档写入格式、`Preset.json`、`PresetModList.json`、`SaveBak` 备份格式与旧版工具保持一致；
- 新增的 `settings.json`、`mod-categories.json` 旧版工具不会读取，不影响回退；
- 支持 Steam 版 Darkest Dungeon；本地 `mods/` 与创意工坊 `workshop/content/262060/` 同时扫描；
- 不修改游戏本体、不注入进程、不修改 `info.json` 的语义。

---

## 常见问题

**Q：点击保存提示写入失败？**  
A：先退出游戏；确认存档目录可写；可在「备份管理」中恢复之前的版本。

**Q：Mod 显示“缺失”怎么办？**  
A：该 Mod 在本地 / 创意工坊目录中未找到，但保存时会保留原条目，不会丢失；可先确认订阅 / 下载状态。

**Q：分类顺序和游戏内顺序不一致？**  
A：工具按分类从上到下写入；如果是游戏内查看，请确认已点「保存修改」，并重启游戏读取存档。

**Q：会被杀毒软件误报吗？**  
A：单文件 exe 未签名，部分杀软会对单文件打包敏感；可从源码自行构建。

---

## 开发说明

本项目的原版工具逆向分析、v2 架构与界面设计、全部代码实现、测试、文档编写以及 GitHub 发布整理，**全程由 DeepSeek 完成**（DeepSeek 模型 / DeepSeek Harness）。

## 致谢

- 原工具：Steam 创意工坊 **《Darkest Dungeon 存档Mod设置工具》**，作者 **Yhank**  
  <https://steamcommunity.com/sharedfiles/filedetails/?id=3299665711>
- v2 为独立重写实现；原工具的作者与社区反馈为本项目提供了需求参考。

## 免责声明

- 本项目为个人学习与 Mod 管理用途的**非官方工具**，与 Red Hook Studios 无关；
- 《Darkest Dungeon》及相关素材、商标归 Red Hook Studios 所有；
- 修改存档有风险，请务必保留备份；作者不对存档损坏、Mod 冲突等后果承担责任；
- 请遵守 Steam 创意工坊与游戏社区的相关规定。

## License

[MIT](LICENSE) · [NOTICE](NOTICE)

---

<details>
<summary>English summary</summary>

An unofficial, open-source mod manager and load-order editor for **Darkest Dungeon** on Windows. It safely edits the DSON binary save (`persist.game.json`), provides manual mod categories, drag-and-drop ordering with insertion indicators, presets, backups, fullscreen/DPI support, and automatic path detection. Requires .NET 8 Desktop Runtime. Not affiliated with Red Hook Studios. MIT licensed.

</details>
