using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using DarkestDungeonModTool.App.Infrastructure;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.App.Views;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;
using Microsoft.Win32;

namespace DarkestDungeonModTool.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly List<RelayCommand> _commands = new();
    private readonly AsyncRelayCommand _rescanCommand;
    private readonly AsyncRelayCommand _applyCommand;
    private readonly AsyncRelayCommand _checkConflictsCommand;

    private const int MaxUndoSteps = 50;
    private sealed record ActiveStateSnapshot(
        string Description,
        List<(string CategoryId, List<SaveModEntry> Mods)> Groups,
        Dictionary<string, string> Assignments);
    private readonly List<ActiveStateSnapshot> _undoStack = new();
    private readonly List<ActiveStateSnapshot> _redoStack = new();

    private List<ModInfo> _localMods = new();
    private List<ModInfo> _steamMods = new();
    private List<ModInfo> _allMods = new();
    private Dictionary<string, ModInfo> _localByTitle = new(StringComparer.Ordinal);
    private Dictionary<string, ModInfo> _steamById = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _scanWarnings = new();
    private DetectedPaths? _detected;

    private bool _isScanning;
    private string _statusText = "准备就绪";
    private string _searchText = string.Empty;
    private string _activeSearchText = string.Empty;
    private int _availableSourceFilter; // 0=全部 1=本地 2=创意工坊
    private SaveGameInfo? _selectedSave;
    private ModInfo? _selectedAvailableMod;
    private ActiveModEntry? _selectedActiveMod;
    private bool _isDirty;
    private int _missingModCount;
    private string _lastScanText = "尚未扫描";
    private string _pathStatusText = "未设置路径";
    private bool _isConfigured;
    private int _availableSortMode;
    private bool _sortAscending = true;
    private ModCategoryData _categoryData = new();

    public MainViewModel(SettingsService.LoadResult loadResult)
    {
        Paths = loadResult.Paths;
        Settings = loadResult.Settings;
        var presetResult = PresetStore.Load(AppPaths.PresetModListPath);
        Presets = presetResult.Presets;
        if (presetResult.Warning is not null) StatusText = presetResult.Warning;

        var categoryResult = ModCategoryStore.Load();
        _categoryData = categoryResult.Data;
        BuildCategoryGroups();
        if (categoryResult.Warning is not null) StatusText = categoryResult.Warning;

        _rescanCommand = new AsyncRelayCommand(() => RescanAsync(), () => !IsScanning);
        _applyCommand = new AsyncRelayCommand(ApplyActiveAsync, () => SelectedSave is not null && IsDirty);
        _checkConflictsCommand = new AsyncRelayCommand(CheckConflictsAsync, () => !IsScanning && ActiveModCount > 1);

        SetPathsCommand = Add(new RelayCommand(OpenPathSettings));
        RescanCommand = _rescanCommand;
        SavePresetCommand = Add(new RelayCommand(SavePreset, () => ActiveModCount > 0));
        ManagePresetsCommand = Add(new RelayCommand(ManagePresets));
        ClearModsCommand = Add(new RelayCommand(ClearActive, () => ActiveModCount > 0));
        ResetModsCommand = Add(new RelayCommand(ResetActive, () => SelectedSave is not null));
        ApplyModsCommand = _applyCommand;
        CheckConflictsCommand = _checkConflictsCommand;
        UndoCommand = Add(new RelayCommand(Undo, () => CanUndo));
        RedoCommand = Add(new RelayCommand(Redo, () => CanRedo));
        RemoveMissingModsCommand = Add(new RelayCommand(RemoveMissingMods, () => MissingModCount > 0));
        BackupManagerCommand = Add(new RelayCommand(OpenBackupManager));
        LaunchGameCommand = Add(new RelayCommand(LaunchGame));
        OpenGameFolderCommand = Add(new RelayCommand(OpenGameFolder));
        OpenSaveFolderCommand = Add(new RelayCommand(OpenSaveFolder));
        OpenDataFolderCommand = Add(new RelayCommand(() => OpenFolder(AppPaths.BaseDir)));
        ToggleThemeCommand = Add(new RelayCommand(ToggleTheme));
        AboutCommand = Add(new RelayCommand(ShowAbout));
        HelpCommand = Add(new RelayCommand(ShowHelp));

        UpdateDlcStates(null);
        UpdatePathStatus();
        ThemeLabel = ThemeService.Current == "light" ? "浅色主题" : "深色主题";
    }

    public PresetPaths Paths { get; }
    public AppSettings Settings { get; }
    public Dictionary<string, List<PresetModEntry>> Presets { get; }

    public ObservableCollection<SaveGameInfo> SaveFiles { get; } = new();
    public BulkObservableCollection<ModInfo> AvailableMods { get; } = new();
    public ObservableCollection<ModCategoryGroup> ModGroups { get; } = new();
    public BulkObservableCollection<object> ActiveDisplayItems { get; } = new();
    public ObservableCollection<DlcStateItem> DlcStates { get; } = new();
    public ObservableCollection<BackupRecord> Backups { get; } = new();

    public RelayCommand SetPathsCommand { get; }
    public AsyncRelayCommand RescanCommand { get; }
    public RelayCommand SavePresetCommand { get; }
    public RelayCommand ManagePresetsCommand { get; }
    public RelayCommand ClearModsCommand { get; }
    public RelayCommand ResetModsCommand { get; }
    public AsyncRelayCommand ApplyModsCommand { get; }
    public AsyncRelayCommand CheckConflictsCommand { get; }
    public RelayCommand UndoCommand { get; }
    public RelayCommand RedoCommand { get; }
    public RelayCommand RemoveMissingModsCommand { get; }
    public RelayCommand BackupManagerCommand { get; }
    public RelayCommand LaunchGameCommand { get; }
    public RelayCommand OpenGameFolderCommand { get; }
    public RelayCommand OpenSaveFolderCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }
    public RelayCommand AboutCommand { get; }
    public RelayCommand HelpCommand { get; }

    public event Action<string>? ToastRequested;

    private static System.Windows.Threading.Dispatcher Dispatcher => Application.Current.Dispatcher;

    // ===================== DLC 状态芯片 =====================
    private static readonly string[] StandardDlcNames =
    {
        "musketeer", "flagellant", "shieldbreaker", "districts",
        "crimson_court", "color_of_madness", "arena_mp", "duelist", "fires_edge", "runaway",
    };

    private void UpdateDlcStates(SaveGameInfo? save)
    {
        DlcStates.Clear();
        var enabled = save is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : save.Dlcs.Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = StandardDlcNames
            .Concat(save?.Dlcs.Select(d => d.Name) ?? Enumerable.Empty<string>())
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var name in names)
        {
            var isOn = enabled.Contains(name);
            var stateKey = save is null ? "none" : isOn ? "on" : "off";
            DlcStates.Add(new DlcStateItem
            {
                Name = name,
                Label = DdText.DlcLabel(name),
                StateKey = stateKey,
                StateText = save is null ? "未选择存档" : isOn ? "开启" : "未开启",
            });
        }
    }

    private void UpdateCounters()
    {
        OnPropertyChanged(nameof(LocalModCount));
        OnPropertyChanged(nameof(SteamModCount));
        OnPropertyChanged(nameof(AvailableModCount));
        OnPropertyChanged(nameof(ActiveModCount));
        OnPropertyChanged(nameof(HasActiveMods));
        OnPropertyChanged(nameof(MissingModCount));
        OnPropertyChanged(nameof(BackupCount));
        OnPropertyChanged(nameof(StatusDetail));
        OnPropertyChanged(nameof(HasPresets));
    }

    // ===================== 状态属性 =====================
    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (!SetProperty(ref _isScanning, value)) return;
            RaiseCommands();
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string LastScanText
    {
        get => _lastScanText;
        private set => SetProperty(ref _lastScanText, value);
    }

    public string PathStatusText
    {
        get => _pathStatusText;
        private set => SetProperty(ref _pathStatusText, value);
    }

    public bool IsConfigured
    {
        get => _isConfigured;
        private set => SetProperty(ref _isConfigured, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value)) return;
            RefreshAvailableMods();
        }
    }

    public string ActiveSearchText
    {
        get => _activeSearchText;
        set
        {
            if (!SetProperty(ref _activeSearchText, value)) return;
            RebuildActiveDisplay();
        }
    }

    public string AvailableSourceFilterLabel => _availableSourceFilter switch
    {
        1 => "仅本地",
        2 => "仅工坊",
        _ => "全部来源",
    };

    public void CycleAvailableSourceFilter()
    {
        _availableSourceFilter = (_availableSourceFilter + 1) % 3;
        OnPropertyChanged(nameof(AvailableSourceFilterLabel));
        RefreshAvailableMods();
        ToastRequested?.Invoke($"可选 Mod 筛选：{AvailableSourceFilterLabel}");
    }

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public string UndoToolTip => _undoStack.Count > 0 ? $"撤销：{_undoStack[^1].Description} (Ctrl+Z)" : "撤销 (Ctrl+Z)";
    public string RedoToolTip => _redoStack.Count > 0 ? $"重做：{_redoStack[^1].Description} (Ctrl+Y)" : "重做 (Ctrl+Y)";

    public string ThemeLabel { get; private set; } = "深色主题";

    public string AppVersionText => $"v{AppMetadata.Version}";

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (!SetProperty(ref _isDirty, value)) return;
            OnPropertyChanged(nameof(DirtyText));
            OnPropertyChanged(nameof(DirtyVisibility));
        }
    }

    public string DirtyText => IsDirty ? "有未保存的修改" : "已与存档同步";
    public Visibility DirtyVisibility => IsDirty ? Visibility.Visible : Visibility.Collapsed;

    public SaveGameInfo? SelectedSave
    {
        get => _selectedSave;
        set
        {
            if (ReferenceEquals(_selectedSave, value)) return;
            if (IsDirty && _selectedSave is not null && value is not null)
            {
                if (!DialogService.Confirm("切换存档",
                        "当前存档的 Mod 列表还有未保存的修改，切换后会丢失。\n是否继续切换？", "继续切换", "取消"))
                {
                    OnPropertyChanged(nameof(SelectedSave));
                    return;
                }
            }
            SelectSaveInternal(value, reloadActiveMods: true);
        }
    }

    public ModInfo? SelectedAvailableMod
    {
        get => _selectedAvailableMod;
        set => SetProperty(ref _selectedAvailableMod, value);
    }

    public ActiveModEntry? SelectedActiveMod
    {
        get => _selectedActiveMod;
        set => SetProperty(ref _selectedActiveMod, value);
    }

    public bool HasSelectedSave => SelectedSave is not null;
    public int LocalModCount => _localMods.Count;
    public int SteamModCount => _steamMods.Count;
    public int AvailableModCount => AvailableMods.Count;
    public int ActiveModCount => ModGroups.Sum(g => g.Mods.Count);
    public bool HasActiveMods => ActiveModCount > 0;
    public int MissingModCount
    {
        get => _missingModCount;
        private set => SetProperty(ref _missingModCount, value);
    }
    public int BackupCount => Backups.Count;
    public bool HasPresets => Presets.Count > 0;

    public string SelectedSaveTitle => SelectedSave is null
        ? "未选择存档"
        : $"{SelectedSave.EstateName} · {SelectedSave.DifficultyLabel}";

    public string SelectedSaveMeta => SelectedSave is null
        ? "请选择左侧的存档"
        : $"最后保存：{SelectedSave.LastWriteTime:yyyy-MM-dd HH:mm}　·　存档 Mod：{SelectedSave.ModCount} 个";

    public string StatusDetail =>
        $"本地 Mod {LocalModCount}　·　创意工坊 {SteamModCount}　·　可选 {AvailableModCount}　·　" +
        $"存档 Mod {ActiveModCount}　·　分类 {ModGroups.Count}　·　缺失 {MissingModCount}　·　备份 {BackupCount}";

    // ===================== 初始化 =====================
    public async Task InitializeAsync()
    {
        _detected = PathDetector.Detect();

        var changed = false;
        if (string.IsNullOrWhiteSpace(Paths.LocalModPath) && _detected.LocalModPath is not null)
        {
            Paths.LocalModPath = _detected.LocalModPath;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(Paths.SteamModPath) && _detected.SteamModPath is not null)
        {
            Paths.SteamModPath = _detected.SteamModPath;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(Paths.SaveFileDirPath) && _detected.SaveFileDirPath is not null)
        {
            Paths.SaveFileDirPath = _detected.SaveFileDirPath;
            changed = true;
        }
        if (changed)
        {
            try
            {
                SettingsService.SavePaths(Paths);
            }
            catch (Exception ex)
            {
                LogService.Warn($"保存自动识别的路径失败：{ex.Message}");
            }
        }
        UpdatePathStatus();

        try
        {
            var cleaned = BackupService.CleanupOld(Settings.BackupRetentionDays);
            if (cleaned > 0) LogService.Info($"启动时自动清理了 {cleaned} 个旧备份。");
        }
        catch (Exception ex)
        {
            LogService.Warn($"清理旧备份失败：{ex.Message}");
        }

        await RescanAsync(confirmDiscard: false);

        if (SaveFiles.Count > 0)
        {
            var target = SaveFiles.FirstOrDefault(s =>
                             string.Equals(s.FilePath, Settings.LastSelectedSavePath, StringComparison.OrdinalIgnoreCase))
                         ?? SaveFiles[0];
            SelectSaveInternal(target, reloadActiveMods: true);
        }

        ShowChangelogIfNeeded();
    }

    private void ShowChangelogIfNeeded()
    {
        if (string.Equals(Settings.LastSeenVersion, AppMetadata.Version, StringComparison.Ordinal)) return;
        Settings.LastSeenVersion = AppMetadata.Version;
        try
        {
            SettingsService.SaveSettings(Settings);
        }
        catch
        {
            // 忽略
        }
        Dispatcher.BeginInvoke(() =>
            DialogService.Info("更新日志", $"欢迎使用 {AppMetadata.Title} v{AppMetadata.Version}\n\n{AppMetadata.ChangeLog}"));
    }

    public void SaveStateOnClose()
    {
        try
        {
            Settings.Theme = ThemeService.Current;
            Settings.LastSelectedSavePath = SelectedSave?.FilePath;
            SettingsService.SavePaths(Paths);
            SettingsService.SaveSettings(Settings);
            PresetStore.Save(AppPaths.PresetModListPath, Presets);
            PersistCategories();
        }
        catch (Exception ex)
        {
            LogService.Error("保存配置失败", ex);
        }
    }

    // ===================== 扫描 =====================
    public async Task RescanAsync(bool confirmDiscard = true)
    {
        if (IsScanning) return;
        if (confirmDiscard && IsDirty && SelectedSave is not null)
        {
            if (!DialogService.Confirm("重新扫描", "重新扫描会重新读取存档与 Mod 列表，当前未保存的修改将丢失。\n是否继续？", "继续扫描", "取消"))
                return;
        }

        IsScanning = true;
        StatusText = "正在扫描存档与 Mod ...";
        var previousPath = SelectedSave?.FilePath;
        try
        {
            Converters.ModImageConverter.ClearCache();
            var paths = Paths;
            var bundle = await Task.Run(() => new ScanBundle
            {
                Scan = ModScanner.Scan(paths.LocalModPath, paths.SteamModPath),
                Saves = SaveGameService.ScanSaves(paths.SaveFileDirPath),
                Backups = BackupService.ListBackups(),
            });

            _localMods = bundle.Scan.LocalMods;
            _steamMods = bundle.Scan.SteamMods;
            _allMods = _localMods.Concat(_steamMods).ToList();
            _localByTitle = _localMods
                .GroupBy(m => m.Identifier, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            _steamById = _steamMods
                .GroupBy(m => m.Identifier, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            _scanWarnings = bundle.Scan.Warnings;

            ReplaceAll(SaveFiles, bundle.Saves);
            ReplaceAll(Backups, bundle.Backups);

            var newSelected = previousPath is null
                ? null
                : SaveFiles.FirstOrDefault(s => string.Equals(s.FilePath, previousPath, StringComparison.OrdinalIgnoreCase));
            if (newSelected is null && SelectedSave is null && SaveFiles.Count > 0)
                newSelected = SaveFiles[0];
            SelectSaveInternal(newSelected, reloadActiveMods: true);
            RefreshAvailableMods();
            UpdateCounters();

            var warningText = _scanWarnings.Count > 0 ? $"，{_scanWarnings.Count} 条警告" : string.Empty;
            var dupText = bundle.Scan.DuplicateLocalCount > 0 ? $"，本地重名 {bundle.Scan.DuplicateLocalCount}" : string.Empty;
            StatusText = $"扫描完成：本地 Mod {LocalModCount} 个，创意工坊 {SteamModCount} 个，存档 {SaveFiles.Count} 个{dupText}{warningText}";
            LastScanText = $"最近扫描：{DateTime.Now:HH:mm:ss}";
            OnPropertyChanged(nameof(StatusDetail));
            OnPropertyChanged(nameof(HasPresets));
            OnPropertyChanged(nameof(LocalModCount));
            OnPropertyChanged(nameof(SteamModCount));
            OnPropertyChanged(nameof(BackupCount));
        }
        catch (Exception ex)
        {
            StatusText = "扫描失败，请检查路径设置";
            LogService.Error("扫描失败", ex);
            DialogService.Error("扫描失败", ex.Message + "\n\n请检查路径设置后重试。");
        }
        finally
        {
            IsScanning = false;
            RaiseCommands();
        }
    }

    private static void ReplaceAll<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private void SelectSaveInternal(SaveGameInfo? save, bool reloadActiveMods)
    {
        _selectedSave = save;
        OnPropertyChanged(nameof(SelectedSave));
        OnPropertyChanged(nameof(HasSelectedSave));
        OnPropertyChanged(nameof(SelectedSaveTitle));
        OnPropertyChanged(nameof(SelectedSaveMeta));
        UpdateDlcStates(save);
        if (reloadActiveMods) LoadActiveModsFromSave();
        RaiseCommands();
    }

    private void LoadActiveModsFromSave()
    {
        ClearHistory();
        foreach (var group in ModGroups) group.Mods.Clear();
        if (SelectedSave is not null)
        {
            foreach (var entry in SelectedSave.Mods)
            {
                var mod = ResolveMod(entry);
                var group = CategoryFor(entry);
                group.Mods.Add(new ActiveModEntry(entry, mod) { Category = group });
            }
        }
        RefreshActiveState();
    }

    public string FormatModDisplayName(SaveModEntry entry)
    {
        var mod = ResolveMod(entry);
        var prefix = entry.IsSteam ? "[工坊]" : "[本地]";
        return mod is not null ? $"{prefix} {mod.Title}" : $"{prefix} {entry.Name}";
    }

    private ModInfo? ResolveMod(SaveModEntry entry)
    {
        return entry.IsSteam
            ? (_steamById.TryGetValue(entry.Name, out var steam) ? steam : null)
            : (_localByTitle.TryGetValue(entry.Name, out var local) ? local : null);
    }

    // ===================== 分类 =====================
    public ModCategoryGroup UncategorizedGroup => ModGroups.First(g => g.IsUncategorized);

    public ModCategoryGroup? FindCategory(string id) => ModGroups.FirstOrDefault(g => g.Id == id);

    private void BuildCategoryGroups()
    {
        ModGroups.Clear();
        var definitions = _categoryData.Categories.OrderBy(c => c.Order).ToList();
        if (definitions.All(d => d.Id != ModCategoryDefaults.UncategorizedId))
        {
            definitions.Add(new ModCategoryDefinition
            {
                Id = ModCategoryDefaults.UncategorizedId,
                Name = "未分类",
                Order = definitions.Count,
            });
        }
        foreach (var definition in definitions)
            ModGroups.Add(new ModCategoryGroup(definition));
        UpdateCategoryOrderIndexes();
    }

    private void UpdateCategoryOrderIndexes()
    {
        for (var i = 0; i < ModGroups.Count; i++) ModGroups[i].SetOrderIndex(i);
    }

    private void SyncCategoryDefinitionsFromGroups()
    {
        _categoryData.Categories = ModGroups.Select((g, i) => new ModCategoryDefinition
        {
            Id = g.Id,
            Name = g.Name,
            Description = g.Description,
            Order = i,
            Collapsed = g.IsCollapsed,
        }).ToList();
    }

    private void PersistCategories()
    {
        try
        {
            SyncCategoryDefinitionsFromGroups();
            ModCategoryStore.Save(_categoryData);
        }
        catch (Exception ex)
        {
            LogService.Warn($"保存分类配置失败：{ex.Message}");
        }
    }

    private ModCategoryGroup CategoryFor(SaveModEntry entry) => CategoryFor(
        entry.IsSteam ? ModSource.Steam : ModSource.Local, entry.Name);

    private ModCategoryGroup CategoryFor(ModSource source, string identifier)
    {
        if (_categoryData.Assignments.TryGetValue(ModCategoryDefaults.Key(source, identifier), out var id)
            && FindCategory(id) is { } group)
        {
            return group;
        }
        return UncategorizedGroup;
    }

    private void AssignCategory(ActiveModEntry entry, ModCategoryGroup group)
    {
        var source = entry.IsSteam ? ModSource.Steam : ModSource.Local;
        _categoryData.Assignments[ModCategoryDefaults.Key(source, entry.Identifier)] = group.Id;
        entry.Category = group;
    }

    public List<ActiveModEntry> FlattenActiveMods()
    {
        var list = new List<ActiveModEntry>(ActiveModCount);
        foreach (var group in ModGroups) list.AddRange(group.Mods);
        return list;
    }

    private ModCategoryGroup? FindGroupContaining(ActiveModEntry entry) =>
        ModGroups.FirstOrDefault(g => g.Mods.Contains(entry));

    /// <summary>根据分类与组内顺序重建右侧列表的显示项（分类头 + 展开后的 Mod 行），支持右侧实时搜索过滤。</summary>
    public void RebuildActiveDisplay()
    {
        var order = 0;
        foreach (var group in ModGroups)
        {
            group.NotifyCount();
            foreach (var entry in group.Mods)
            {
                entry.Category = group;
                entry.SetOrder(order++);
            }
        }

        var filter = ActiveSearchText?.Trim() ?? string.Empty;
        var items = new List<object>(ModGroups.Count + order);
        if (string.IsNullOrEmpty(filter))
        {
            foreach (var group in ModGroups)
            {
                items.Add(group);
                if (group.IsCollapsed) continue;
                foreach (var entry in group.Mods) items.Add(entry);
            }
        }
        else
        {
            foreach (var group in ModGroups)
            {
                var matched = group.Mods.Where(e => MatchesActiveFilter(e, filter)).ToList();
                if (matched.Count == 0) continue;
                items.Add(group);
                foreach (var entry in matched) items.Add(entry);
            }
        }

        ActiveDisplayItems.ReplaceAll(items);
        OnPropertyChanged(nameof(ActiveModCount));
        OnPropertyChanged(nameof(HasActiveMods));
        OnPropertyChanged(nameof(StatusDetail));
    }

    private static bool MatchesActiveFilter(ActiveModEntry entry, string filter)
    {
        if (entry.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)) return true;
        if (entry.Identifier.Contains(filter, StringComparison.OrdinalIgnoreCase)) return true;
        if (entry.Mod is { } mod)
        {
            if (mod.FolderName.Contains(filter, StringComparison.OrdinalIgnoreCase)) return true;
            if (mod.Tags.Any(t => t.Contains(filter, StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    // ===================== 分类操作 =====================
    public ModCategoryGroup? AddCategory(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return null;
        if (ModGroups.Any(g => string.Equals(g.Name, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            DialogService.Info("新建分类", $"分类「{name}」已存在。");
            return null;
        }
        var definition = new ModCategoryDefinition
        {
            Id = "custom_" + Guid.NewGuid().ToString("N"),
            Name = name,
            Order = ModGroups.Count - 1,
        };
        var group = new ModCategoryGroup(definition);
        ModGroups.Insert(ModGroups.IndexOf(UncategorizedGroup), group);
        UpdateCategoryOrderIndexes();
        PersistCategories();
        RebuildActiveDisplay();
        StatusText = $"已新建分类「{name}」，可将 Mod 拖拽到该分类标题下";
        return group;
    }

    public bool RenameCategory(ModCategoryGroup group, string name)
    {
        name = name.Trim();
        if (name.Length == 0) return false;
        if (ModGroups.Any(g => !ReferenceEquals(g, group) &&
                               string.Equals(g.Name, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            DialogService.Info("重命名分类", $"分类「{name}」已存在。");
            return false;
        }
        group.Name = name;
        PersistCategories();
        StatusText = $"已重命名分类为「{name}」";
        return true;
    }

    public void DeleteCategory(ModCategoryGroup group)
    {
        if (group.IsUncategorized) return;
        ClearHistory();
        var uncategorized = UncategorizedGroup;
        foreach (var entry in group.Mods.ToList())
        {
            group.Mods.Remove(entry);
            uncategorized.Mods.Add(entry);
            entry.Category = uncategorized;
            var source = entry.IsSteam ? ModSource.Steam : ModSource.Local;
            _categoryData.Assignments.Remove(ModCategoryDefaults.Key(source, entry.Identifier));
        }
        ModGroups.Remove(group);
        UpdateCategoryOrderIndexes();
        PersistCategories();
        RefreshActiveState();
        StatusText = $"已删除分类「{group.Name}」，其 Mod 已移入“未分类”";
    }

    public void MoveCategory(ModCategoryGroup group, int delta)
    {
        if (group.IsUncategorized) return;
        var index = ModGroups.IndexOf(group);
        var max = ModGroups.Count - 2; // 未分类固定在最后
        var target = Math.Clamp(index + delta, 0, max);
        if (target == index) return;
        ModGroups.Move(index, target);
        UpdateCategoryOrderIndexes();
        PersistCategories();
        RebuildActiveDisplay();
        RefreshDirty();
        RaiseCommands();
        StatusText = $"分类顺序已调整：{group.Name} → 第 {target + 1} 位（影响游戏加载顺序）";
    }

    public void ToggleCategoryCollapsed(ModCategoryGroup group)
    {
        group.IsCollapsed = !group.IsCollapsed;
        PersistCategories();
        RebuildActiveDisplay();
    }

    public void ToggleAllCategories()
    {
        var collapse = ModGroups.Any(g => !g.IsCollapsed);
        foreach (var group in ModGroups) group.IsCollapsed = collapse;
        PersistCategories();
        RebuildActiveDisplay();
        StatusText = collapse ? "已收起全部分类" : "已展开全部分类";
    }

    public void MoveEntriesToCategory(IEnumerable<ActiveModEntry> entries, ModCategoryGroup target)
    {
        var candidates = entries.Distinct().Where(e =>
        {
            var source = FindGroupContaining(e);
            return source is not null && !ReferenceEquals(source, target);
        }).ToList();
        if (candidates.Count == 0) return;

        PushUndo($"移动 {candidates.Count} 个 Mod 到「{target.Name}」");
        foreach (var entry in candidates)
        {
            var source = FindGroupContaining(entry);
            if (source is null) continue;
            source.Mods.Remove(entry);
            target.Mods.Add(entry);
            AssignCategory(entry, target);
        }
        if (target.IsCollapsed) target.IsCollapsed = false;
        PersistCategories();
        RefreshActiveState();
        StatusText = $"已移动 {candidates.Count} 个 Mod 到分类「{target.Name}」";
    }

    // ===================== 可选列表 =====================
    private void RefreshAvailableMods()
    {
        var activeKeys = FlattenActiveMods()
            .Select(a => (a.IsSteam ? "S:" : "L:") + a.Identifier)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var filter = SearchText?.Trim() ?? string.Empty;

        var filtered = new List<ModInfo>(_allMods.Count);
        foreach (var mod in _allMods)
        {
            if (_availableSourceFilter == 1 && mod.IsSteam) continue;
            if (_availableSourceFilter == 2 && !mod.IsSteam) continue;
            var key = (mod.IsSteam ? "S:" : "L:") + mod.Identifier;
            if (activeKeys.Contains(key)) continue;
            if (!MatchesFilter(mod, filter)) continue;
            filtered.Add(mod);
        }

        Comparison<ModInfo> comparison = AvailableSortMode switch
        {
            0 => (a, b) => a.IsSteam != b.IsSteam
                ? (a.IsSteam ? 1 : -1)
                : StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title),
            1 => (a, b) => a.IsSteam != b.IsSteam
                ? (a.IsSteam ? -1 : 1)
                : StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title),
            _ => (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title),
        };
        filtered.Sort(comparison);
        if (!_sortAscending) filtered.Reverse();
        AvailableMods.ReplaceAll(filtered);

        OnPropertyChanged(nameof(AvailableModCount));
        OnPropertyChanged(nameof(StatusDetail));
    }

    /// <summary>可选列表排序模式：0 本地优先，1 创意工坊优先，2 纯名称；再次点击切换升降序。</summary>
    public int AvailableSortMode
    {
        get => _availableSortMode;
        private set => SetProperty(ref _availableSortMode, value);
    }

    public string AvailableSortLabel => AvailableSortMode switch
    {
        0 => "本地优先",
        1 => "创意工坊优先",
        _ => "按名称",
    };

    public void CycleAvailableSort()
    {
        if (_availableSortMode == 2)
        {
            _sortAscending = !_sortAscending;
        }
        else
        {
            _availableSortMode++;
            _sortAscending = true;
        }
        AvailableSortMode = _availableSortMode;
        RefreshAvailableMods();
        var direction = _sortAscending ? "升序" : "降序";
        ToastRequested?.Invoke($"可选 Mod 排序：{AvailableSortLabel} · {direction}");
    }

    private static bool MatchesFilter(ModInfo mod, string filter)
    {
        if (string.IsNullOrEmpty(filter)) return true;
        return mod.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
               || mod.Identifier.Contains(filter, StringComparison.OrdinalIgnoreCase)
               || mod.FolderName.Contains(filter, StringComparison.OrdinalIgnoreCase)
               || mod.Tags.Any(t => t.Contains(filter, StringComparison.OrdinalIgnoreCase));
    }

    // ===================== Mod 列表操作 =====================
    public void AddAvailableMods(IEnumerable<ModInfo> mods) => AddAvailableModsToGroup(mods, null, int.MaxValue);

    /// <summary>把可选 Mod 加入右侧列表；targetGroup 为空时按已保存的映射 / 未分类处理。</summary>
    public void AddAvailableModsToGroup(IEnumerable<ModInfo> mods, ModCategoryGroup? targetGroup, int insertIndex)
    {
        var existing = FlattenActiveMods()
            .Select(a => (a.IsSteam ? "S:" : "L:") + a.Identifier)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toAdd = new List<ModInfo>();
        foreach (var mod in mods)
        {
            var key = (mod.IsSteam ? "S:" : "L:") + mod.Identifier;
            if (existing.Add(key)) toAdd.Add(mod);
        }
        if (toAdd.Count == 0) return;

        PushUndo($"添加 {toAdd.Count} 个 Mod");
        var lastGroup = UncategorizedGroup;
        var nextIndex = targetGroup is null ? 0 : Math.Clamp(insertIndex, 0, targetGroup.Mods.Count);
        foreach (var mod in toAdd)
        {
            var entry = new SaveModEntry
            {
                Name = mod.Identifier,
                Source = mod.IsSteam ? DdConstants.SteamModSource : DdConstants.LocalModSource,
            };
            var active = new ActiveModEntry(entry, mod);
            var group = targetGroup ?? CategoryFor(mod.Source, mod.Identifier);
            if (targetGroup is not null) AssignCategory(active, targetGroup);
            else active.Category = group;
            if (group.IsCollapsed) group.IsCollapsed = false;
            var index = targetGroup is null ? group.Mods.Count : Math.Clamp(nextIndex++, 0, group.Mods.Count);
            group.Mods.Insert(index, active);
            lastGroup = group;
        }
        if (targetGroup is not null) PersistCategories();
        RefreshActiveState();
        StatusText = $"已添加 {toAdd.Count} 个 Mod 到“{lastGroup.Name}”（记得点击“保存修改”写入存档）";
    }

    public void RemoveActiveEntries(IEnumerable<ActiveModEntry> entries)
    {
        var list = entries.Distinct().ToList();
        if (list.Count == 0) return;
        PushUndo($"移除 {list.Count} 个 Mod");
        foreach (var entry in list)
        {
            var group = FindGroupContaining(entry);
            group?.Mods.Remove(entry);
        }
        RefreshActiveState();
        StatusText = $"已从存档列表移除 {list.Count} 个 Mod";
    }

    private void RemoveMissingMods()
    {
        var missing = FlattenActiveMods().Where(m => m.IsMissing).ToList();
        if (missing.Count == 0) return;
        if (!DialogService.Confirm("清理缺失 Mod",
                $"确定将当前列表中的 {missing.Count} 个缺失 Mod 全部移除吗？\n移除后可通过 Ctrl+Z 撤销，或点击“保存修改”写入存档。",
                "全部移除", "取消", DialogIcon.Warning))
            return;
        RemoveActiveEntries(missing);
        ToastRequested?.Invoke($"已清理 {missing.Count} 个缺失 Mod");
    }

    private bool MoveSingle(ActiveModEntry entry, int delta)
    {
        var group = FindGroupContaining(entry);
        if (group is null) return false;
        var index = group.Mods.IndexOf(entry);
        if (index < 0) return false;

        if (delta < 0 && index == 0)
        {
            var previous = ModGroups.ElementAtOrDefault(ModGroups.IndexOf(group) - 1);
            if (previous is null || previous.IsUncategorized) return false;
            group.Mods.RemoveAt(index);
            previous.Mods.Add(entry);
            if (previous.IsCollapsed) previous.IsCollapsed = false;
            AssignCategory(entry, previous);
            return true;
        }
        if (delta > 0 && index == group.Mods.Count - 1)
        {
            var next = ModGroups.ElementAtOrDefault(ModGroups.IndexOf(group) + 1);
            if (next is null) return false;
            group.Mods.RemoveAt(index);
            next.Mods.Insert(0, entry);
            if (next.IsCollapsed) next.IsCollapsed = false;
            AssignCategory(entry, next);
            return true;
        }

        var target = Math.Clamp(index + delta, 0, group.Mods.Count - 1);
        if (target == index) return false;
        group.Mods.Move(index, target);
        return true;
    }

    public void MoveActive(ActiveModEntry entry, int delta)
    {
        PushUndo(delta < 0 ? "上移 Mod" : "下移 Mod");
        if (!MoveSingle(entry, delta))
        {
            PopLastUndo();
            return;
        }
        PersistCategories();
        RefreshActiveState();
    }

    /// <summary>多选上移/下移：上移按从前到后，下移按从后到前，保持相对顺序。</summary>
    public void MoveSelected(IEnumerable<ActiveModEntry> entries, int delta)
    {
        var ordered = entries.Distinct().OrderBy(e => e.Order).ToList();
        if (ordered.Count == 0) return;
        if (delta > 0) ordered.Reverse();
        PushUndo(delta < 0 ? $"上移 {ordered.Count} 个 Mod" : $"下移 {ordered.Count} 个 Mod");
        var changed = false;
        foreach (var entry in ordered)
            if (MoveSingle(entry, delta)) changed = true;
        if (!changed)
        {
            PopLastUndo();
            return;
        }
        PersistCategories();
        RefreshActiveState();
    }

    /// <summary>把某个 Mod 移动到目标分类的指定位置（拖拽用）。</summary>
    public void MoveActiveToCategory(ActiveModEntry entry, ModCategoryGroup targetGroup, int insertIndex)
    {
        var source = FindGroupContaining(entry);
        if (source is null) return;
        if (ReferenceEquals(source, targetGroup))
        {
            var oldIndex = source.Mods.IndexOf(entry);
            var target = Math.Clamp(insertIndex, 0, source.Mods.Count);
            if (oldIndex < target) target--;
            target = Math.Clamp(target, 0, source.Mods.Count - 1);
            if (target == oldIndex) return;
            PushUndo($"调整「{entry.Title}」顺序");
            source.Mods.Move(oldIndex, target);
        }
        else
        {
            PushUndo($"移动「{entry.Title}」到「{targetGroup.Name}」");
            source.Mods.Remove(entry);
            var target = Math.Clamp(insertIndex, 0, targetGroup.Mods.Count);
            targetGroup.Mods.Insert(target, entry);
            if (targetGroup.IsCollapsed) targetGroup.IsCollapsed = false;
            AssignCategory(entry, targetGroup);
        }
        PersistCategories();
        RefreshActiveState();
        StatusText = $"已移动「{entry.Title}」到分类「{targetGroup.Name}」";
    }

    public void AddModsAtEnd(IEnumerable<ModInfo> mods) => AddAvailableMods(mods);

    private void RefreshActiveState()
    {
        MissingModCount = ModGroups.Sum(g => g.Mods.Count(m => m.IsMissing));
        RebuildActiveDisplay();
        RefreshAvailableMods();
        RefreshDirty();
        OnPropertyChanged(nameof(ActiveModCount));
        OnPropertyChanged(nameof(HasActiveMods));
        OnPropertyChanged(nameof(StatusDetail));
        RaiseCommands();
    }

    private void RefreshDirty()
    {
        IsDirty = ComputeDirty();
        RaiseCommands();
    }

    private bool ComputeDirty()
    {
        var current = FlattenActiveMods();
        if (SelectedSave is null) return current.Count > 0;
        var saved = SelectedSave.Mods;
        if (saved.Count != current.Count) return true;
        for (var i = 0; i < saved.Count; i++)
        {
            if (!string.Equals(saved[i].Name, current[i].Identifier, StringComparison.Ordinal)) return true;
            if (!string.Equals(saved[i].Source, current[i].Entry.Source, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // ===================== 撤销 / 重做 =====================
    private ActiveStateSnapshot CaptureSnapshot(string description)
    {
        var groups = ModGroups
            .Select(g => (g.Id, g.Mods.Select(m => m.Entry).ToList()))
            .ToList();
        var assignments = new Dictionary<string, string>(_categoryData.Assignments, StringComparer.Ordinal);
        return new ActiveStateSnapshot(description, groups, assignments);
    }

    private void PushUndo(string description)
    {
        _undoStack.Add(CaptureSnapshot(description));
        if (_undoStack.Count > MaxUndoSteps) _undoStack.RemoveAt(0);
        _redoStack.Clear();
        NotifyHistoryChanged();
    }

    private void PopLastUndo()
    {
        if (_undoStack.Count == 0) return;
        _undoStack.RemoveAt(_undoStack.Count - 1);
        NotifyHistoryChanged();
    }

    private void ClearHistory()
    {
        if (_undoStack.Count == 0 && _redoStack.Count == 0) return;
        _undoStack.Clear();
        _redoStack.Clear();
        NotifyHistoryChanged();
    }

    private void NotifyHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoToolTip));
        OnPropertyChanged(nameof(RedoToolTip));
    }

    private void RestoreSnapshot(ActiveStateSnapshot snapshot)
    {
        _categoryData.Assignments = new Dictionary<string, string>(snapshot.Assignments, StringComparer.Ordinal);
        foreach (var group in ModGroups) group.Mods.Clear();
        var groupById = ModGroups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        foreach (var (catId, entries) in snapshot.Groups)
        {
            var target = groupById.TryGetValue(catId, out var g) ? g : UncategorizedGroup;
            foreach (var entry in entries)
            {
                var mod = ResolveMod(entry);
                target.Mods.Add(new ActiveModEntry(entry, mod) { Category = target });
            }
        }
        PersistCategories();
        RefreshActiveState();
    }

    public void Undo()
    {
        if (_undoStack.Count == 0) return;
        var snapshot = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _redoStack.Add(CaptureSnapshot(snapshot.Description));
        RestoreSnapshot(snapshot);
        NotifyHistoryChanged();
        StatusText = $"已撤销：{snapshot.Description}";
        ToastRequested?.Invoke($"已撤销：{snapshot.Description}");
    }

    public void Redo()
    {
        if (_redoStack.Count == 0) return;
        var snapshot = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _undoStack.Add(CaptureSnapshot(snapshot.Description));
        RestoreSnapshot(snapshot);
        NotifyHistoryChanged();
        StatusText = $"已重做：{snapshot.Description}";
        ToastRequested?.Invoke($"已重做：{snapshot.Description}");
    }

    // ===================== 冲突检测 =====================
    private async Task CheckConflictsAsync()
    {
        var active = FlattenActiveMods();
        if (active.Count < 2)
        {
            DialogService.Info("Mod 冲突检测", "当前存档 Mod 数量不足 2 个，无需检测冲突。");
            return;
        }

        var ordered = new List<ModConflictDetector.OrderedMod>(active.Count);
        var missingCount = 0;
        for (var i = 0; i < active.Count; i++)
        {
            var entry = active[i];
            if (entry.Mod is null || string.IsNullOrEmpty(entry.FolderPath))
            {
                missingCount++;
                continue;
            }
            ordered.Add(new ModConflictDetector.OrderedMod(
                i + 1,
                entry.Identifier,
                entry.Title,
                entry.IsSteam ? ModSource.Steam : ModSource.Local,
                entry.FolderPath));
        }

        IsScanning = true;
        StatusText = "正在扫描已启用 Mod 的文件冲突 ...";
        try
        {
            var report = await Task.Run(() => ModConflictDetector.Analyze(ordered, missingCount));
            StatusText = report.ConflictingFileCount > 0
                ? $"冲突检测完成：发现 {report.ConflictingFileCount} 个同名冲突文件（涉及 {report.ConflictingModCount} 个 Mod，耗时 {report.Elapsed.TotalMilliseconds:0} ms）"
                : $"冲突检测完成：已扫描 {report.ScannedModCount} 个 Mod，未发现同名文件冲突（耗时 {report.Elapsed.TotalMilliseconds:0} ms）";
            var window = new ConflictWindow(report) { Owner = DialogService.ActiveWindow() };
            window.ShowDialog();
        }
        catch (Exception ex)
        {
            LogService.Error("冲突检测失败", ex);
            DialogService.Error("冲突检测失败", ex.Message);
            StatusText = "冲突检测失败";
        }
        finally
        {
            IsScanning = false;
            RaiseCommands();
        }
    }

    private void ClearActive()
    {
        if (ActiveModCount == 0) return;
        if (!DialogService.Confirm("清空 Mod 列表", "确定要清空当前的存档 Mod 列表吗？\n清空后可通过 Ctrl+Z 撤销，仍需点击“保存修改”才会写入存档。", "清空", "取消"))
            return;
        PushUndo("清空 Mod 列表");
        foreach (var group in ModGroups) group.Mods.Clear();
        RefreshActiveState();
        StatusText = "已清空存档 Mod 列表（尚未写入存档）";
    }

    private void ResetActive()
    {
        if (SelectedSave is null) return;
        if (IsDirty && !DialogService.Confirm("还原 Mod 列表", "将放弃当前修改，恢复为存档中记录的 Mod 列表。\n是否继续？", "还原", "取消"))
            return;
        LoadActiveModsFromSave();
        StatusText = "已还原为存档中记录的 Mod 列表";
    }

    // ===================== 应用修改 =====================
    private async Task ApplyActiveAsync()
    {
        if (SelectedSave is null)
        {
            DialogService.Info("提示", "请先在左侧选择一个存档。");
            return;
        }
        if (!IsDirty)
        {
            DialogService.Info("提示", "当前 Mod 列表与存档一致，无需写入。");
            return;
        }

        var mods = FlattenActiveMods().Select(a => a.Entry).ToList();
        var message = $"即将把 {mods.Count} 个 Mod 写入存档「{SelectedSave.EstateName}」。\n" +
                      "写入顺序按右侧分类从上到下排列（分类顺序 = 游戏加载顺序）。";
        if (MissingModCount > 0)
            message += $"\n其中 {MissingModCount} 个 Mod 当前未找到，但会保持原样写入。";
        message += Settings.AutoBackup ? "\n\n写入前会自动备份当前存档。" : "\n\n注意：自动备份已关闭！";
        if (IsGameRunning())
            message += "\n\n⚠ 检测到《暗黑地牢》正在运行，强烈建议先退出游戏再写入存档！";
        else
            message += "\n建议在未运行游戏时写入存档。";
        if (!DialogService.Confirm("保存修改", message, "写入存档", "取消")) return;

        IsScanning = true;
        StatusText = "正在写入存档 ...";
        try
        {
            if (Settings.AutoBackup)
            {
                try
                {
                    var backup = await Task.Run(() => BackupService.CreateBackup(SelectedSave));
                    RefreshBackups();
                    LogService.Info($"写入前备份：{backup.FileName}");
                }
                catch (Exception ex)
                {
                    LogService.Error("写入前备份失败", ex);
                    if (!DialogService.Confirm("备份失败",
                            "创建存档备份失败：" + ex.Message + "\n\n是否仍要继续写入存档？", "继续写入", "取消"))
                        return;
                }
            }

            await Task.Run(() => SaveGameService.WriteMods(SelectedSave.FilePath, mods));

            var updated = SaveGameService.Load(SelectedSave.FilePath);
            var index = SaveFiles.IndexOf(SelectedSave);
            if (index >= 0) SaveFiles[index] = updated;
            SelectSaveInternal(updated, reloadActiveMods: true);
            RefreshBackups();

            StatusText = $"已成功写入存档：{updated.EstateName}（{updated.ModCount} 个 Mod）";
            ToastRequested?.Invoke("已保存修改并写入存档");
            LogService.Info($"应用 Mod 列表成功：{updated.EstateName} / {updated.ModCount} 个");
        }
        catch (Exception ex)
        {
            LogService.Error("写入存档失败", ex);
            StatusText = "写入存档失败";
            DialogService.Error("写入失败",
                ex.Message + "\n\n存档未被修改（或已中止）。可在“备份管理”中恢复之前版本。");
        }
        finally
        {
            IsScanning = false;
            RaiseCommands();
        }
    }

    // ===================== 预设 =====================
    private void SavePreset()
    {
        if (ActiveModCount == 0)
        {
            DialogService.Info("保存预设", "当前存档 Mod 列表为空，无法保存预设。");
            return;
        }
        var defaultName = $"预设 {DateTime.Now:MM-dd HH:mm}";
        var name = DialogService.Prompt("保存预设", "为当前 Mod 列表输入预设名称：", defaultName);
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (Presets.ContainsKey(name) &&
            !DialogService.Confirm("覆盖预设", $"预设「{name}」已存在，是否覆盖？", "覆盖", "取消"))
            return;

        var list = FlattenActiveMods().Select(a => new PresetModEntry
        {
            ModName = a.Identifier,
            Source = a.IsSteam ? ModSource.Steam : ModSource.Local,
        }).ToList();
        Presets[name] = list;
        PersistPresets();
        OnPropertyChanged(nameof(HasPresets));
        StatusText = $"已保存预设「{name}」（{list.Count} 个 Mod，按当前分类顺序）";
        ToastRequested?.Invoke($"已保存预设：{name}");
    }

    private void ManagePresets()
    {
        var window = new PresetManagerWindow(this) { Owner = DialogService.ActiveWindow() };
        window.ShowDialog();
    }

    public List<(PresetModEntry Entry, ModInfo? Mod)> ResolvePreset(string name)
    {
        var result = new List<(PresetModEntry, ModInfo?)>();
        if (!Presets.TryGetValue(name, out var list)) return result;
        foreach (var entry in list)
        {
            ModInfo? mod = null;
            if (entry.ModName is not null)
            {
                mod = entry.Source == ModSource.Steam
                    ? (_steamById.TryGetValue(entry.ModName, out var steam) ? steam : null)
                    : (_localByTitle.TryGetValue(entry.ModName, out var local) ? local : null);
            }
            result.Add((entry, mod));
        }
        return result;
    }

    public void ApplyPresetEntries(string name)
    {
        var resolved = ResolvePreset(name);
        if (resolved.Count == 0)
        {
            DialogService.Info("应用预设", $"预设「{name}」为空。");
            return;
        }
        var missing = resolved.Where(r => r.Mod is null).ToList();
        if (missing.Count > 0)
        {
            var detail = string.Join("\n", missing.Take(12).Select(m => "· " + (m.Entry.ModName ?? "?")));
            if (missing.Count > 12) detail += $"\n… 以及其他 {missing.Count - 12} 个";
            if (!DialogService.Confirm("预设中有缺失的 Mod",
                    $"预设「{name}」中有 {missing.Count} 个 Mod 未在当前扫描结果中找到：\n\n{detail}\n\n" +
                    "继续应用会把这些项以“缺失”状态保留在列表中（可稍后手动移除）。\n是否继续？", "继续应用", "取消"))
                return;
        }

        PushUndo($"应用预设「{name}」");
        foreach (var group in ModGroups) group.Mods.Clear();
        foreach (var (entry, mod) in resolved)
        {
            var saveEntry = new SaveModEntry
            {
                Name = entry.ModName ?? string.Empty,
                Source = entry.Source == ModSource.Steam ? DdConstants.SteamModSource : DdConstants.LocalModSource,
            };
            if (string.IsNullOrWhiteSpace(saveEntry.Name)) continue;
            var active = new ActiveModEntry(saveEntry, mod);
            var group = CategoryFor(saveEntry);
            active.Category = group;
            group.Mods.Add(active);
        }
        RefreshActiveState();
        StatusText = $"已载入预设「{name}」（{ActiveModCount} 个 Mod，按分类整理），点击“保存修改”写入存档";
        ToastRequested?.Invoke($"已载入预设：{name}");
    }

    public bool CreatePresetFromCurrent(string name, out int count)
    {
        var current = FlattenActiveMods();
        count = current.Count;
        name = name.Trim();
        if (name.Length == 0) return false;
        var list = current.Select(a => new PresetModEntry
        {
            ModName = a.Identifier,
            Source = a.IsSteam ? ModSource.Steam : ModSource.Local,
        }).ToList();
        Presets[name] = list;
        PersistPresets();
        OnPropertyChanged(nameof(HasPresets));
        return true;
    }

    public bool RenamePreset(string oldName, string newName)
    {
        newName = newName.Trim();
        if (newName.Length == 0) return false;
        if (newName == oldName) return true;
        if (Presets.ContainsKey(newName))
        {
            DialogService.Info("重命名预设", $"预设「{newName}」已存在。");
            return false;
        }
        if (!Presets.TryGetValue(oldName, out var value)) return false;
        var rebuilt = new Dictionary<string, List<PresetModEntry>>();
        foreach (var pair in Presets)
        {
            if (pair.Key == oldName) rebuilt[newName] = value;
            else rebuilt[pair.Key] = pair.Value;
        }
        Presets.Clear();
        foreach (var pair in rebuilt) Presets[pair.Key] = pair.Value;
        PersistPresets();
        return true;
    }

    public void DeletePreset(string name)
    {
        if (!Presets.Remove(name)) return;
        PersistPresets();
        OnPropertyChanged(nameof(HasPresets));
        StatusText = $"已删除预设「{name}」";
    }

    public int ImportPresets(string path)
    {
        var imported = PresetStore.Import(path);
        var added = 0;
        foreach (var pair in imported)
        {
            var name = pair.Key;
            var suffix = 2;
            while (Presets.ContainsKey(name)) name = $"{pair.Key} ({suffix++})";
            Presets[name] = pair.Value;
            added++;
        }
        PersistPresets();
        OnPropertyChanged(nameof(HasPresets));
        return added;
    }

    public void ExportPresets(string path)
    {
        PresetStore.Export(path, Presets);
    }

    private void PersistPresets()
    {
        try
        {
            PresetStore.Save(AppPaths.PresetModListPath, Presets);
        }
        catch (Exception ex)
        {
            LogService.Error("保存预设文件失败", ex);
            DialogService.Error("保存预设失败", ex.Message);
        }
    }

    // ===================== 备份 =====================
    public void RefreshBackups()
    {
        try
        {
            var list = BackupService.ListBackups();
            ReplaceAll(Backups, list);
            OnPropertyChanged(nameof(BackupCount));
            OnPropertyChanged(nameof(StatusDetail));
        }
        catch (Exception ex)
        {
            LogService.Warn($"读取备份列表失败：{ex.Message}");
        }
    }

    private void OpenBackupManager()
    {
        RefreshBackups();
        var window = new BackupWindow(this) { Owner = DialogService.ActiveWindow() };
        window.ShowDialog();
    }

    public BackupRecord? CreateBackupNow()
    {
        if (SelectedSave is null)
        {
            DialogService.Info("备份存档", "请先选择一个存档。");
            return null;
        }
        try
        {
            var record = BackupService.CreateBackup(SelectedSave);
            RefreshBackups();
            ToastRequested?.Invoke($"已备份存档：{record.FileName}");
            StatusText = $"已创建存档备份：{record.FileName}（{record.DisplaySize}）";
            return record;
        }
        catch (Exception ex)
        {
            LogService.Error("手动备份失败", ex);
            DialogService.Error("备份失败", ex.Message);
            return null;
        }
    }

    public async Task RestoreBackupAsync(BackupRecord record)
    {
        if (SelectedSave is null)
        {
            DialogService.Info("恢复备份", "请先在主界面选择一个存档，作为恢复目标。");
            return;
        }
        var target = SelectedSave;
        var message = $"将把备份「{record.FileName}」恢复到存档「{target.EstateName}」。\n" +
                      $"备份时间：{record.DisplayTime}\n" +
                      (string.IsNullOrEmpty(record.Difficulty) ? "" : $"难度：{DdText.DifficultyLabel(record.Difficulty)}\n") +
                      $"\n恢复前会先自动备份当前存档。是否继续？";
        if (!DialogService.Confirm("恢复存档备份", message, "恢复", "取消")) return;

        StatusText = "正在恢复备份 ...";
        try
        {
            var result = await Task.Run(() => BackupService.Restore(record, target));
            RefreshBackups();
            await RescanAsync(confirmDiscard: false);
            var refreshed = SaveFiles.FirstOrDefault(s =>
                string.Equals(s.FolderPath, target.FolderPath, StringComparison.OrdinalIgnoreCase));
            if (refreshed is not null) SelectSaveInternal(refreshed, reloadActiveMods: true);
            StatusText = $"已恢复备份「{record.FileName}」，共 {result.RestoredFileCount} 个文件";
            ToastRequested?.Invoke("存档已从备份恢复");
        }
        catch (Exception ex)
        {
            LogService.Error("恢复备份失败", ex);
            DialogService.Error("恢复失败", ex.Message);
            StatusText = "恢复备份失败";
        }
    }

    public void DeleteBackup(BackupRecord record)
    {
        if (!DialogService.Confirm("删除备份", $"确定删除备份「{record.FileName}」吗？此操作不可撤销。", "删除", "取消"))
            return;
        try
        {
            BackupService.Delete(record);
            RefreshBackups();
            StatusText = $"已删除备份：{record.FileName}";
        }
        catch (Exception ex)
        {
            DialogService.Error("删除备份失败", ex.Message);
        }
    }

    public int CleanupBackups()
    {
        var days = Math.Max(1, Settings.BackupRetentionDays);
        if (!DialogService.Confirm("清理旧备份", $"将删除超过 {days} 天的存档备份，是否继续？", "清理", "取消"))
            return 0;
        var count = BackupService.CleanupOld(days);
        RefreshBackups();
        StatusText = count > 0 ? $"已清理 {count} 个旧备份" : "没有需要清理的旧备份";
        return count;
    }

    // ===================== 路径 =====================
    public void ApplyPaths(PresetPaths paths)
    {
        Paths.LocalModPath = paths.LocalModPath;
        Paths.SteamModPath = paths.SteamModPath;
        Paths.SaveFileDirPath = paths.SaveFileDirPath;
        try
        {
            SettingsService.SavePaths(Paths);
        }
        catch (Exception ex)
        {
            LogService.Warn($"保存路径配置失败：{ex.Message}");
        }
        UpdatePathStatus();
        _ = RescanAsync(confirmDiscard: false);
    }

    private void OpenPathSettings()
    {
        var window = new PathSettingsWindow(this) { Owner = DialogService.ActiveWindow() };
        window.ShowDialog();
    }

    public DetectedPaths DetectPaths() => PathDetector.Detect();

    private void UpdatePathStatus()
    {
        var saveOk = !string.IsNullOrWhiteSpace(Paths.SaveFileDirPath) && Directory.Exists(Paths.SaveFileDirPath);
        var localOk = !string.IsNullOrWhiteSpace(Paths.LocalModPath) && Directory.Exists(Paths.LocalModPath);
        var steamOk = !string.IsNullOrWhiteSpace(Paths.SteamModPath) && Directory.Exists(Paths.SteamModPath);
        IsConfigured = saveOk && (localOk || steamOk);
        PathStatusText = IsConfigured
            ? "路径已配置"
            : saveOk || localOk || steamOk
                ? "部分路径无效，请检查设置"
                : "未设置路径";
    }

    // ===================== 工具 =====================
    private static bool IsGameRunning()
    {
        try
        {
            return DdConstants.GameProcessNames.Any(name => Process.GetProcessesByName(name).Length > 0);
        }
        catch
        {
            return false;
        }
    }

    public string? GameDirectory
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Paths.LocalModPath))
            {
                var trimmed = Paths.LocalModPath.TrimEnd('\\', '/');
                var parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent)) return parent;
            }
            return _detected?.GameDir;
        }
    }

    private void LaunchGame()
    {
        try
        {
            Process.Start(new ProcessStartInfo("steam://rungameid/" + DdConstants.SteamAppId) { UseShellExecute = true });
            StatusText = "已请求通过 Steam 启动游戏";
            ToastRequested?.Invoke("正在通过 Steam 启动游戏");
            return;
        }
        catch
        {
            // 尝试直接启动游戏
        }
        var gameDir = GameDirectory;
        var exe = gameDir is null
            ? null
            : DdConstants.GameExeRelativePaths
                .Select(rel => Path.Combine(gameDir, rel))
                .FirstOrDefault(File.Exists);
        if (exe is not null)
        {
            try
            {
                Process.Start(new ProcessStartInfo(exe)
                {
                    WorkingDirectory = Path.GetDirectoryName(exe) ?? gameDir,
                    UseShellExecute = true,
                });
                StatusText = "已启动游戏";
                return;
            }
            catch (Exception ex)
            {
                DialogService.Error("启动游戏失败", ex.Message);
                return;
            }
        }
        DialogService.Info("启动游戏", "未找到 Steam 或游戏目录。请先设置正确的路径，或手动启动游戏。");
    }

    private void OpenGameFolder()
    {
        var dir = GameDirectory;
        if (dir is null || !Directory.Exists(dir))
        {
            DialogService.Info("打开游戏目录", "未找到游戏目录，请先在路径设置中指定本地 Mod 文件夹。");
            return;
        }
        OpenFolder(dir);
    }

    private void OpenSaveFolder()
    {
        var path = SelectedSave?.FolderPath;
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            path = Paths.SaveFileDirPath;
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
        {
            DialogService.Info("打开存档目录", "未找到存档目录，请先在路径设置中指定。");
            return;
        }
        OpenFolder(path);
    }

    public void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DialogService.Error("打开目录失败", ex.Message);
        }
    }

    public void OpenModFolder(object? item)
    {
        var folder = item switch
        {
            ModInfo mod => mod.FolderPath,
            ActiveModEntry entry => entry.FolderPath,
            _ => null,
        };
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            DialogService.Info("打开 Mod 目录", "该 Mod 未被扫描到，无法打开目录。");
            return;
        }
        OpenFolder(folder);
    }

    public void OpenSteamPage(object? item)
    {
        string? id = item switch
        {
            ModInfo mod when mod.IsSteam => mod.Identifier,
            ActiveModEntry entry when entry.IsSteam => entry.Identifier,
            _ => null,
        };
        if (string.IsNullOrEmpty(id))
        {
            DialogService.Info("创意工坊", "只有创意工坊 Mod 才能跳转到 Steam 页面。");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo($"steam://url/CommunityFilePage/{id}") { UseShellExecute = true });
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo($"https://steamcommunity.com/sharedfiles/filedetails/?id={id}") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DialogService.Error("打开 Steam 页面失败", ex.Message);
            }
        }
    }

    public void CopyIdentifier(object? item)
    {
        string? text = item switch
        {
            ModInfo mod => mod.Identifier,
            ActiveModEntry entry => entry.Identifier,
            SaveGameInfo save => save.FilePath,
            _ => null,
        };
        if (text is null) return;
        try
        {
            Clipboard.SetText(text);
            ToastRequested?.Invoke("已复制到剪贴板");
        }
        catch
        {
            // 忽略
        }
    }

    private void ToggleTheme()
    {
        var theme = ThemeService.Toggle();
        Settings.Theme = theme;
        ThemeLabel = theme == "light" ? "浅色主题" : "深色主题";
        OnPropertyChanged(nameof(ThemeLabel));
        try
        {
            SettingsService.SaveSettings(Settings);
        }
        catch
        {
            // 忽略
        }
        StatusText = theme == "light" ? "已切换到浅色主题" : "已切换到深色主题";
    }

    private void ShowAbout()
    {
        var window = new AboutWindow { Owner = DialogService.ActiveWindow() };
        window.ShowDialog();
    }

    private void ShowHelp()
    {
        var window = new AboutWindow(startWithHelp: true) { Owner = DialogService.ActiveWindow() };
        window.ShowDialog();
    }

    // ===================== 内部工具 =====================
    private RelayCommand Add(RelayCommand command)
    {
        _commands.Add(command);
        return command;
    }

    private void RaiseCommands()
    {
        foreach (var command in _commands) command.RaiseCanExecuteChanged();
        _rescanCommand.RaiseCanExecuteChanged();
        _applyCommand.RaiseCanExecuteChanged();
        _checkConflictsCommand.RaiseCanExecuteChanged();
    }
}
