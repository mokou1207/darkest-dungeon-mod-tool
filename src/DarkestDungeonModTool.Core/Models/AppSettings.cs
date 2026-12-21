namespace DarkestDungeonModTool.Core.Models;

/// <summary>窗口位置/状态记忆。</summary>
public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; } = 1400;
    public double Height { get; set; } = 880;
    public bool IsMaximized { get; set; }
    public bool IsFullscreen { get; set; }
    public bool HasValidPosition { get; set; }
}

/// <summary>新版专属设置（CustomData/settings.json），不影响旧版文件。</summary>
public sealed class AppSettings
{
    public int Version { get; set; } = 2;
    public string Theme { get; set; } = "dark";
    public WindowPlacement Window { get; set; } = new();
    public int BackupRetentionDays { get; set; } = 15;
    public bool AutoBackup { get; set; } = true;
    public string? LastSelectedSavePath { get; set; }
    public string? LastSeenVersion { get; set; }
    public bool ShowHiddenMods { get; set; }
    public bool ConfirmBeforeApply { get; set; } = true;
}

/// <summary>应用元信息。</summary>
public static class AppMetadata
{
    public const string Title = "暗黑地牢 Mod 管理器";
    public const string EnglishTitle = "Darkest Dungeon Mod Tool";
    public const string Version = "2.2.0";
    public const string BuildTag = "v2.2.0";

    public const string ChangeLog = """
        【v2.2.0 全面优化：冲突检测 / 撤销重做 / 性能提升 / BUG 修复】
        1. 新增 Mod 文件冲突检测：一键扫描当前存档所有已启用 Mod 的同名覆写文件，按加载顺序清晰标注谁覆盖谁，支持按文件或按 Mod 组查看并导出报告；
        2. 新增撤销 / 重做（Ctrl+Z / Ctrl+Y）：所有添加、移除、拖拽、上下移、跨分类移动、清空、应用预设操作均可随时撤销与重做（最多 50 步）；
        3. 新增右侧“存档 Mod”实时搜索、左侧来源快速筛选（全部 / 本地 / 创意工坊）与一键清理缺失 Mod；
        4. 新增备份差异对比：在备份管理中无需恢复即可直接查看备份与当前存档的 Mod 增删与顺序变化；
        5. 新增常用快捷键：Ctrl+S 保存修改、Ctrl+Z/Y 撤销重做、Delete 移除选中、Alt+↑/↓ 调整顺序、Ctrl+F 搜索；
        6. 性能优化：Mod 扫描改为多线程并发；列表改用批量刷新（消除 150+ Mod 时的界面卡顿）；图片缓存优化零磁盘阻塞；DSON 序列化与哈希优化为单趟 O(N) 零多余分配；
        7. BUG 修复：修复游戏进程检测（Darkest.exe）、批量拖入多 Mod 顺序反转、拖入折叠分类视觉消失、最小化关闭窗口坐标异常、备份设置未立即落盘、保存提示重复文案等问题。

        【v2.1.4 修复拖拽插入位置跳变】
        1. 拖拽目标改为按行几何位置计算，行与行之间的空隙也能正确插入；
        2. 修复指针落在行间空隙时指示线跳到列表末尾、松开后 Mod 被移到末尾的问题；
        3. 指示线与实际落点使用同一个目标位置，拖到 124/125 之间就会插在两者之间。

        【v2.1.3 界面细节修复】
        1. 分类说明 Tooltip 自动换行，长描述不再被截断；
        2. 分类排序改为金色“第N类”标签，与 Mod 行的数字加载序号明确区分；
        3. 拖拽排序新增金色插入位置指示线（两端带圆点），松开前即可看到目标位置；
        4. 修复未选中的 Mod 无法直接拖拽的问题：现在从任意 Mod 上按住拖动即可。

        【v2.1.2 修复分类展开/收起后的列表错位】
        1. 修复展开或收起分类后，部分 Mod 行丢失卡片背景、与分类标题样式串行的问题；
        2. 右侧列表改为统一的容器样式，分类标题与 Mod 行不再共用虚拟化容器；
        3. 展开/收起、新建或调整分类后，自动把该分类标题滚动回可见位置，不再停在列表中段。

        【v2.1.1 分类改为完全手动】
        1. 移除“自动归类”按钮与首次启动的自动归类提示：分类不再做任何关键词猜测；
        2. 现有 Mod 默认全部位于“未分类”，需要你手动拖拽 / 右键移动到分类；
        3. 分类的新建、重命名、删除、展开收起、排序等手动功能保持不变。

        【v2.1.0 存档 Mod 分类管理】
        1. 右侧“存档 Mod”按分类卡片展示，默认按《MOD 排序参考（由上至下）》预置 14 个分类；
        2. 分类可自定义：支持新建、重命名、删除分类，分类上下移动即调整游戏加载顺序；
        3. 展开 / 收起：每个分类可单独折叠，也可一键展开/收起全部；状态自动记忆；
        4. 归类方式：拖拽 Mod 到分类标题，或右键“移动到分类”；
        5. 分类映射持久化：Mod→分类关系保存在 CustomData/mod-categories.json，跨存档、跨预设复用；
        6. 兼容旧数据：存档写入格式、预设文件、备份格式均不变，旧版工具仍可读取。

        【v2.0.0 全新重构版】
        1. 全屏 / 窗口化：F11 一键全屏，Esc 退出，支持窗口记忆与最大化；
        2. 界面重做：可缩放的深色地牢风格界面，支持高 DPI 与任意窗口尺寸；
        3. 存档安全：DSON 二进制编辑全程保留所有未知字段，写入前自检、写入前自动备份；
        4. 备份管理：可视化存档备份列表，可一键恢复、删除、清理，保留天数可配置；
        5. 便捷操作：一键启动游戏、打开游戏/存档/Mod 目录、Steam 创意工坊跳转；
        6. 自动识别：自动查找 Steam、游戏、创意工坊与存档目录；
        7. 预设管理：新建/重命名/删除/导入/导出/预览预设，兼容旧版预设文件；
        8. 列表增强：搜索过滤、排序、多选添加移除、拖拽排序、上移下移；
        9. 状态提示：DLC 状态芯片、存档信息、Mod 数量、缺失 Mod 提醒；
        10. 细节修复：修复旧版若干边界问题，单实例运行、错误日志、浅色/深色主题。
        """;

    public const string OriginalNote =
        "本工具基于 Steam 创意工坊《Darkest Dungeon 存档Mod设置工具》（作者：Yhank）改进而来，" +
        "v2 为独立重写实现，存档格式、预设格式与旧版数据完全兼容。";
}
