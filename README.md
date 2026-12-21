# 暗黑地牢 Mod 管理器 · Darkest Dungeon Mod Tool

> 面向《暗黑地牢》（Darkest Dungeon）的**非官方** Mod 列表 / 加载顺序管理器。  
> 安全编辑 `persist.game.json` 的 DSON 二进制存档，支持分类管理、拖拽排序、**冲突检测**、**撤销重做**、预设、备份恢复、全屏与高 DPI。
>
> 本工具基于 Steam 创意工坊作品 **《Darkest Dungeon 存档Mod设置工具》**（作者：Yhank）的使用体验与功能需求改进而来：  
> <https://steamcommunity.com/sharedfiles/filedetails/?id=3299665711>  
> v2 是独立重写、源码公开的实现（自 v2.2.0 起采用 **MITNC-1.0 / MIT + NO CLAUDE** 许可），未包含原工具的代码或二进制文件。
>
> GitHub 仓库：<https://github.com/mokou1207/darkest-dungeon-mod-tool>

![界面预览](docs/images/preview.png)

<p align="center">
  <a href="https://github.com/mokou1207/darkest-dungeon-mod-tool/actions/workflows/build.yml"><img alt="build" src="https://github.com/mokou1207/darkest-dungeon-mod-tool/actions/workflows/build.yml/badge.svg" /></a>
  <a href="https://www.deepseek.com"><img alt="made with DeepSeek" src="https://img.shields.io/badge/made%20with-DeepSeek-4D6BFE" /></a>
  <img alt=".NET" src="https://img.shields.io/badge/.NET-8.0-512BD4" />
  <img alt="Platform" src="https://img.shields.io/badge/Windows-10%2F11%20x64-0078D4" />
  <img alt="Version" src="https://img.shields.io/badge/version-2.2.0-C9A15B" />
  <a href="https://github.com/the-shop/mitnc/blob/main/LICENSE"><img alt="License: MITNC-1.0" src="https://img.shields.io/badge/License-MITNC--1.0-red.svg" /></a>
</p>

---

## 简介

暗黑地牢的 Mod 加载顺序保存在存档文件 `persist.game.json` 中。这个文件实际是 **DSON 二进制格式**（不是 JSON），直接手改很容易损坏存档。

本工具用 .NET 8 + WPF 重写，提供：

- 可视化编辑 Mod 加载顺序，写入前自动备份、写入后重读校验；
- 按分类整理 Mod（Boss 强化、汉化、修复、功能、人物、怪物、区域、皮肤、美化……）；
- 分类可新建 / 重命名 / 删除 / 展开收起 / 上下移动，分类顺序即游戏加载顺序；
- 拖拽排序带**插入位置指示线**，跨分类移动；
- **Mod 文件冲突检测**：一键找出同名覆盖资源，按加载顺序标注谁覆盖谁；
- **撤销 / 重做（50 步）**、右侧实时搜索、左侧来源筛选、一键清理缺失 Mod；
- **备份差异对比**：恢复前先看备份与当前存档的 Mod 增删和顺序变化；
- 预设管理、备份管理、Steam / 游戏 / 存档目录自动识别；
- 深色 / 浅色主题、全屏（F11）、高 DPI、窗口状态记忆。

界面语言为简体中文。

---

## 功能

### 存档 Mod 管理
- 读取 / 修改 / 保存 `applied_ugcs_1_0` Mod 列表；
- 保留存档中所有未知字段、标志位与结构顺序；
- 写入前自检、可选自动备份、写入后重新解析校验；
- 缺失 Mod 会保留在列表中并标记，不会静默丢失，也可一键清理；
- 支持多选添加 / 移除、上移 / 下移、Ctrl+Z/Y 撤销重做。

### 分类管理（v2.1+）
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
- 按 Esc 或拖出列表会取消并隐藏指示线；
- 多选拖入时保持原始顺序；拖入折叠分类会自动展开目标分类。

![拖拽插入指示线](docs/images/drag-indicator.png)

### Mod 文件冲突检测（v2.2.0 新增）

![Mod 文件冲突检测报告](docs/images/conflict-window.png)

- 后台并发扫描当前存档所有已启用 Mod 的游戏资源文件，自动忽略 `project.xml`、`workshop.vdf`、预览图、README 等元数据；
- 按《暗黑地牢》加载优先级（序号更小者优先并覆盖序号更大者）建立冲突索引；
- 两种视图：
  - **按 Mod 覆盖关系汇总**：列出 `#A 覆盖 #B`、冲突文件数与样本路径；
  - **按冲突文件明细**：标注资源类别、生效 Mod 与被覆盖 Mod；
- 支持实时过滤、复制报告文本、导出 `.txt` 报告；
- 提示：汉化 / 修复补丁 / 皮肤覆盖原 Mod 通常属于正常现象；两个大型玩法 / 怪物 Mod 覆盖同一文件时，用拖拽或上下移调整谁在上方（上方生效）。

### 撤销 / 重做与搜索（v2.2.0 新增）
- **50 步撤销 / 重做（`Ctrl+Z` / `Ctrl+Y`）**：添加、移除、拖拽、上下移、跨分类移动、清空、应用预设、清理缺失 Mod 等操作均可撤销；
- 工具栏按钮的 Tooltip 会显示即将撤销 / 重做的具体操作；
- 右侧「存档 Mod」标题栏支持实时搜索（名称 / ID / 文件夹 / 标签），自动隐藏无命中分类并展开命中分类，清空后恢复原折叠状态；
- 左侧「可选 Mod」支持来源筛选：全部来源 / 仅本地 / 仅创意工坊；
- 菜单「工具 → 一键清理缺失 Mod」可批量移除所有未扫描到的缺失 Mod（可撤销）。

### 存档备份 / 预设 / 差异对比
- 写入前自动备份（默认开启）；
- 备份列表可视化：恢复、删除、清理、保留天数设置、恢复前自动再备份；
- **备份差异对比**：在备份管理中选择历史备份即可查看与当前存档的共同 Mod 数、顺序变化、将新增 / 移除的 Mod，无需先恢复；
- 预设管理：新建、重命名、删除、导入 / 导出、预览、应用；
- 兼容旧版 `Preset.json`、`PresetModList.json`、`SaveBak/*.zip`。

### 性能与稳定性（v2.2.0）
- Mod 扫描多线程并发；列表批量刷新（`BulkObservableCollection<T>`）；预览图内存缓存与负缓存；DSON 单趟 O(N) 序列化与零分配哈希；
- 修复：游戏进程检测（实际进程 `Darkest.exe`）、批量拖入顺序反转、拖入折叠分类视觉消失、最小化关闭窗口坐标异常、备份设置未立即落盘、右键分类标题误触发菜单、保存提示重复文案；
- 修复窄窗口下工具栏按钮被“最近扫描 / 保存修改”遮挡的问题（最近扫描时间移至标题栏）。

### 其它
- 一键启动游戏（Steam 协议 / 可执行文件回退）、打开游戏 / 存档 / Mod 目录、跳转 Steam 创意工坊；
- DLC 状态芯片、Mod 数量、缺失统计；
- 单实例运行、错误日志、明暗主题、F11 全屏、窗口位置记忆。

---

## 下载与运行

1. 打开仓库的 **Releases** 页面，下载最新的 `DarkestDungeonModTool-v2.2.0-win-x64.zip`；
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
5. 可选：点击「冲突检测」检查同名覆写文件，按报告调整顺序。
6. 点击右上角「保存修改」写入存档。写入前会自动备份，建议先退出游戏。
7. 操作失误可随时 `Ctrl+Z` 撤销；不想写入时直接关闭并放弃修改即可，存档不会被改动。

> ⚠️ 修改存档前请先退出游戏；工具不会替你退出游戏。  
> ⚠️ 首次使用请先自行备份存档，或在工具内使用「备份管理」。

---

## 快捷键

| 快捷键 | 功能 |
| --- | --- |
| `F5` | 重新扫描存档、Mod 与备份 |
| `Ctrl + S` | 保存修改并写入存档（自动备份） |
| `Ctrl + Z` / `Ctrl + Y` | 撤销 / 重做 Mod 列表编辑（最多 50 步） |
| `Ctrl + F` | 聚焦搜索框（焦点在右侧列表时聚焦右侧筛选框，否则聚焦左侧） |
| `Delete` | 移除右侧列表选中的 Mod |
| `Alt + ↑` / `Alt + ↓` | 上移 / 下移右侧选中的 Mod（可跨分类） |
| `F11` / `Esc` | 切换全屏 / 退出全屏 |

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
  DarkestDungeonModTool-v2.2.0-win-x64.zip
  SHA256SUMS.txt
```

发布为框架依赖单文件 exe（约 0.65 MB），需要目标机器安装 .NET 8 Desktop Runtime。

### 运行测试

`tests/CoreTests` 默认运行分类、预设、冲突检测等纯逻辑测试。存档与备份相关集成测试需要指定一个真实的 DSON 存档副本：

```powershell
$env:DDMODTOOL_TEST_SAVE = "D:\path\to\persist.game.json"
# 可选：读取旧版预设文件
$env:DDMODTOOL_TEST_PRESETS = "D:\path\to\PresetModList.json"
dotnet run --project tests/CoreTests/CoreTests.csproj -c Release
```

未设置 `DDMODTOOL_TEST_SAVE` 时，存档集成测试会以 `SKIP` 跳过，测试进程仍返回成功（适合 CI）。带真实存档样本的完整测试结果为 `passed=44 failed=0 skipped=0`。

---

## 项目结构

```
src/
  DarkestDungeonModTool.Core/    # DSON、存档读写、扫描、备份、预设、分类、冲突检测（net8.0）
  DarkestDungeonModTool.App/     # WPF 界面、冲突报告窗口、批量集合、撤销重做（net8.0-windows）
tests/
  CoreTests/                     # 无第三方测试框架的控制台测试
docs/
  功能分析报告.md                 # 原版工具分析 + v2 重写、v2.2.0 优化与测试记录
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

- 存档写入格式、`Preset.json`、`PresetModList.json`、`mod-categories.json`、`SaveBak` 备份格式与旧版工具保持一致；
- v2.2.0 无需迁移任何旧数据即可直接升级；
- 支持 Steam 版 Darkest Dungeon；本地 `mods/` 与创意工坊 `workshop/content/262060/` 同时扫描；
- 不修改游戏本体、不注入进程、不修改 `info.json` 的语义。

---

## 常见问题

**Q：冲突检测显示很多“冲突文件”是正常的吗？**  
A：正常。汉化、修复补丁、皮肤、整合包等经常覆盖原 Mod 的同类文件；报告按加载顺序（上方优先）列出覆盖关系。重点是检查两个玩法 / 怪物 / 职业大 Mod 是否互相覆盖。

**Q：点击保存提示写入失败？**  
A：先退出游戏；确认存档目录可写；可在「备份管理」中恢复之前的版本。

**Q：Mod 显示“缺失”怎么办？**  
A：该 Mod 在本地 / 创意工坊目录中未找到，但保存时会保留原条目，不会丢失；可先确认订阅 / 下载状态，或使用「工具 → 一键清理缺失 Mod」。

**Q：分类顺序和游戏内顺序不一致？**  
A：工具按分类从上到下写入；如果是游戏内查看，请确认已点「保存修改」，并重启游戏读取存档。

**Q：会被杀毒软件误报吗？**  
A：单文件 exe 未签名，部分杀软会对单文件打包敏感；可从源码自行构建。

**Q：可以商用吗？**  
A：可以。自 v2.2.0 起采用 **MITNC-1.0（MIT + NO CLAUDE）**：对普通个人、团队与公司保持 MIT 式宽松许可（可商用、修改、分发）；但 **Anthropic, PBC** 及其关联方、代表其行事的个人/承包商，以及 Claude 相关的爬虫、训练/评估/蒸馏管线、产品与内部研究模型被明确排除，不授予任何权利。详见 [LICENSE](LICENSE) 与 <https://github.com/the-shop/mitnc>。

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
- 请遵守 Steam 创意工坊与游戏社区的相关规定；
- 本项目按“现状”提供，不附带任何担保；许可条款以 [LICENSE](LICENSE) 为准。

## License

自 **v2.2.0** 起，本项目采用 **MIT + NO CLAUDE License（MITNC-1.0）**，SPDX：`LicenseRef-MITNC-1.0`。

- 对普通个人、团队与公司：MIT 式宽松许可，可自由使用、修改、合并、发布、分发、再许可与销售；
- 对 **Anthropic, PBC** 及其关联方、代表其行事的个人/承包商，以及 Claude 相关的爬虫、训练/评估/蒸馏管线、产品与内部研究模型：**不授予任何许可或权利**（详见 LICENSE 第 2 节）；
- 任何再分发或衍生作品必须保留版权声明、许可声明与第 2 节，且不得向 Excluded Party 再许可；
- 这是 **source-available** 许可，不是 OSI 开源许可；GitHub 会显示为 Other / 自定义许可；
- 许可原文/上游：<https://github.com/the-shop/mitnc>。

详见 [LICENSE](LICENSE) · [NOTICE](NOTICE)。

> v2.1.4 及更早版本曾以 MIT 许可发布；已分发的旧版本继续适用其原许可。自 v2.2.0 起的新版本与后续提交适用 MITNC-1.0。

---

<details>
<summary>English summary</summary>

An unofficial, source-available mod manager and load-order editor for **Darkest Dungeon** on Windows. It safely edits the DSON binary save (`persist.game.json`), and provides manual mod categories, drag-and-drop ordering with insertion indicators, mod file conflict detection, 50-step undo/redo, search and source filters, backup diff comparison, presets, fullscreen/DPI support, and automatic path detection. Requires .NET 8 Desktop Runtime. Not affiliated with Red Hook Studios.

License: **MITNC-1.0 (MIT + NO CLAUDE)** from v2.2.0 onward: MIT-style permissive terms for everyone except Anthropic, PBC and its affiliates / Claude-related systems, which are excluded and granted no rights. Source-available, not OSI open source. Earlier versions were MIT licensed. See LICENSE and https://github.com/the-shop/mitnc.

</details>
