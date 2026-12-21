using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DarkestDungeonModTool.App.Infrastructure;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;
using DarkestDungeonModTool.App.ViewModels;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;

namespace DarkestDungeonModTool.App.Views;

public partial class MainWindow : Window
{
    private readonly SettingsService.LoadResult _startupConfig;
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.4) };

    private bool _isFullscreen;
    private Rect _restoreBounds;
    private WindowState _restoreState = WindowState.Normal;
    private bool _pendingFullscreen;

    private Point _dragStartPoint;
    private object? _dragItem;

    public MainWindow(SettingsService.LoadResult startupConfig)
    {
        _startupConfig = startupConfig;
        InitializeComponent();
        _viewModel = new MainViewModel(startupConfig);
        DataContext = _viewModel;

        _pendingFullscreen = startupConfig.Settings.Window.IsFullscreen;

        _viewModel.ToastRequested += ShowToast;
        ThemeService.ThemeChanged += OnThemeChanged;
        SourceInitialized += (_, _) =>
        {
            ApplyInitialPlacement();
            NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        };
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync();
        if (_pendingFullscreen)
        {
            _pendingFullscreen = false;
            EnterFullscreen();
        }
    }

    // ===================== 窗口位置 / 全屏 =====================
    /// <summary>
    /// 使用 Win32 显示器 DPI 计算真实工作区。WPF 的 SystemParameters.WorkArea
    /// 在混合 DPI / 高缩放下会返回物理像素，直接使用会把窗口排到屏幕外。
    /// </summary>
    private void ApplyInitialPlacement()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var scale = NativeMethods.GetWindowScale(this);
        if (scale <= 0) scale = 1.0;
        var workPx = NativeMethods.GetMonitorWorkAreaPixels(this);
        var work = new Rect(workPx.X / scale, workPx.Y / scale, workPx.Width / scale, workPx.Height / scale);

        var placement = _startupConfig.Settings.Window;
        double width, height, left, top;
        if (placement.HasValidPosition && placement.Width >= MinWidth && placement.Height >= MinHeight)
        {
            width = Math.Min(placement.Width, work.Width - 20);
            height = Math.Min(placement.Height, work.Height - 20);
            left = Math.Clamp(placement.Left, work.Left - 10, work.Right - width + 10);
            top = Math.Clamp(placement.Top, work.Top - 10, work.Bottom - height + 10);
        }
        else
        {
            width = Math.Min(1320, work.Width - 24);
            height = Math.Min(800, work.Height - 24);
            left = work.Left + (work.Width - width) / 2;
            top = work.Top + (work.Height - height) / 2;
        }

        Width = Math.Max(MinWidth, width);
        Height = Math.Max(MinHeight, height);
        Left = Math.Max(work.Left - 10, left);
        Top = Math.Max(work.Top - 10, top);

        LogService.Info($"窗口定位: scale={scale:0.###} workPx={workPx} workDip={work} " +
                        $"-> Left={Left:0.#} Top={Top:0.#} Width={Width:0.#} Height={Height:0.#}");

        if (placement.IsMaximized) WindowState = WindowState.Maximized;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && _isFullscreen)
        {
            ExitFullscreen();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (ActiveList.IsKeyboardFocusWithin) ActiveSearchBox.Focus();
            else AvailableSearchBox.Focus();
            e.Handled = true;
            return;
        }
        // 避免在输入框中误触发列表快捷键
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;

        if (e.Key == Key.Delete && ActiveList.IsKeyboardFocusWithin)
        {
            var entries = SelectedActiveEntries();
            if (entries.Count > 0)
            {
                _viewModel.RemoveActiveEntries(entries);
                e.Handled = true;
            }
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0 && ActiveList.IsKeyboardFocusWithin)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Up)
            {
                MoveSelection(-1);
                e.Handled = true;
            }
            else if (key == Key.Down)
            {
                MoveSelection(1);
                e.Handled = true;
            }
        }
    }

    private void ToggleFullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (_isFullscreen) ExitFullscreen();
        else EnterFullscreen();
    }

    private void EnterFullscreen()
    {
        if (_isFullscreen) return;
        _restoreState = WindowState;
        _restoreBounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, Width, Height)
            : RestoreBounds;

        var screen = NativeMethods.GetMonitorBounds(this); // 物理像素
        var matrix = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var topLeft = matrix.Transform(new Point(screen.Left, screen.Top));
        var bottomRight = matrix.Transform(new Point(screen.Right, screen.Bottom));

        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Left = topLeft.X;
        Top = topLeft.Y;
        Width = Math.Max(200, bottomRight.X - topLeft.X);
        Height = Math.Max(200, bottomRight.Y - topLeft.Y);
        Topmost = true;
        _isFullscreen = true;
        FullscreenMenuItem.Header = "退出全屏 (F11)";
    }

    private void ExitFullscreen()
    {
        if (!_isFullscreen) return;
        Topmost = false;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize;
        Left = _restoreBounds.Left;
        Top = _restoreBounds.Top;
        Width = Math.Max(MinWidth, _restoreBounds.Width);
        Height = Math.Max(MinHeight, _restoreBounds.Height);
        WindowState = _restoreState;
        _isFullscreen = false;
        FullscreenMenuItem.Header = "全屏 (F11)";
    }

    private void ToggleMaximize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void ToggleTopmost_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        TopmostMenuItem.Header = Topmost ? "✓ 窗口置顶" : "窗口置顶";
    }

    // ===================== 关闭 / 状态保存 =====================
    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_viewModel.IsDirty && _viewModel.SelectedSave is not null)
        {
            if (!DialogService.Confirm("退出程序",
                    "当前存档的 Mod 列表还有未保存的修改，退出后这些修改会丢失。\n确定要退出吗？", "退出", "取消"))
            {
                e.Cancel = true;
                return;
            }
        }

        var placement = new WindowPlacement { HasValidPosition = true };
        if (_isFullscreen)
        {
            placement.Left = _restoreBounds.Left;
            placement.Top = _restoreBounds.Top;
            placement.Width = _restoreBounds.Width;
            placement.Height = _restoreBounds.Height;
            placement.IsMaximized = _restoreState == WindowState.Maximized;
            placement.IsFullscreen = true;
        }
        else if (WindowState is WindowState.Maximized or WindowState.Minimized)
        {
            var bounds = RestoreBounds;
            placement.Left = bounds.Left;
            placement.Top = bounds.Top;
            placement.Width = Math.Max(MinWidth, bounds.Width);
            placement.Height = Math.Max(MinHeight, bounds.Height);
            placement.IsMaximized = WindowState == WindowState.Maximized;
        }
        else
        {
            placement.Left = Left;
            placement.Top = Top;
            placement.Width = Math.Max(MinWidth, Width);
            placement.Height = Math.Max(MinHeight, Height);
        }
        _startupConfig.Settings.Window = placement;
        _viewModel.SaveStateOnClose();
    }

    private void OnThemeChanged(string theme)
    {
        NativeMethods.SetDarkTitleBar(this, theme == "dark");
    }

    // ===================== 菜单 / 工具栏 =====================
    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void ShowChangelog_Click(object sender, RoutedEventArgs e)
        => DialogService.Info("更新日志", $"当前版本：v{AppMetadata.Version}\n\n{AppMetadata.ChangeLog}");

    private void BackupNow_Click(object sender, RoutedEventArgs e) => _viewModel.CreateBackupNow();

    private void AddSelected_Click(object sender, RoutedEventArgs e)
        => _viewModel.AddAvailableMods(SelectedAvailableMods());

    private void CycleSourceFilter_Click(object sender, RoutedEventArgs e) => _viewModel.CycleAvailableSourceFilter();

    private void SortAvailableBySource_Click(object sender, RoutedEventArgs e) => _viewModel.CycleAvailableSort();

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
        => _viewModel.RemoveActiveEntries(SelectedActiveEntries());

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelection(-1);

    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelection(1);

    private void MoveSelection(int delta)
    {
        var entries = SelectedActiveEntries();
        if (entries.Count == 0) return;
        _viewModel.MoveSelected(entries, delta);
        ReselectActive(entries);
    }

    private void ReselectActive(IReadOnlyCollection<ActiveModEntry> entries)
    {
        ActiveList.SelectedItems.Clear();
        foreach (var entry in entries) ActiveList.SelectedItems.Add(entry);
        var first = entries.FirstOrDefault();
        if (first is not null) ActiveList.ScrollIntoView(first);
    }

    private void MoveTop_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedActiveEntries().FirstOrDefault() is not { Category: { } group } entry) return;
        _viewModel.MoveActiveToCategory(entry, group, 0);
        ReselectActive(new[] { entry });
    }

    private void MoveBottom_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedActiveEntries().FirstOrDefault() is not { Category: { } group } entry) return;
        _viewModel.MoveActiveToCategory(entry, group, group.Mods.Count);
        ReselectActive(new[] { entry });
    }

    // ===================== 列表双击 / 拖拽 =====================
    private void AvailableList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<ListBoxItem>(source) is null) return;
        var mods = SelectedAvailableMods().ToList();
        if (mods.Count == 0 && _viewModel.SelectedAvailableMod is { } single) mods.Add(single);
        if (mods.Count > 0) _viewModel.AddAvailableMods(mods);
    }

    private void ActiveList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (container?.DataContext is ModCategoryGroup group)
        {
            _viewModel.ToggleCategoryCollapsed(group);
            e.Handled = true;
            return;
        }
        if (container?.DataContext is not ActiveModEntry) return;
        var entries = SelectedActiveEntries().ToList();
        if (entries.Count > 0) _viewModel.RemoveActiveEntries(entries);
    }

    private void ActiveList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _viewModel.SelectedActiveMod = ActiveList.SelectedItems.OfType<ActiveModEntry>().FirstOrDefault();
    }

    private void ActiveList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = ActiveList.ContextMenu;
        if (menu is null) return;

        var hitContainer = FindAncestor<ListBoxItem>(Mouse.DirectlyOver as DependencyObject);
        if (hitContainer?.DataContext is ModCategoryGroup)
        {
            // 右键点在分类标题上时不弹出针对 Mod 的菜单
            e.Handled = true;
            return;
        }

        // 右键点击未选中的 Mod 时先选中它，保证“移动到分类”等操作有目标
        if (hitContainer?.DataContext is ActiveModEntry clicked && !ActiveList.SelectedItems.Contains(clicked))
        {
            ActiveList.SelectedItem = clicked;
        }

        var entries = SelectedActiveEntries();
        var hasEntries = entries.Count > 0;
        foreach (var item in menu.Items.OfType<MenuItem>())
            item.IsEnabled = hasEntries;

        var moveMenu = menu.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Tag as string) == "MoveToCategory");
        if (moveMenu is not null)
        {
            moveMenu.Items.Clear();
            foreach (var group in _viewModel.ModGroups)
            {
                var item = new MenuItem { Header = group.Name, Tag = group, IsEnabled = hasEntries };
                item.Click += MoveToCategoryItem_Click;
                moveMenu.Items.Add(item);
            }
            moveMenu.IsEnabled = hasEntries;
        }
    }

    private void MoveToCategoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: ModCategoryGroup group }) return;
        var entries = SelectedActiveEntries();
        if (entries.Count == 0) return;
        _viewModel.MoveEntriesToCategory(entries, group);
    }

    // ===================== 分类操作 =====================
    private static ModCategoryGroup? CategoryFromSender(object sender) =>
        (sender as FrameworkElement)?.DataContext as ModCategoryGroup;

    private void ToggleCategory_Click(object sender, RoutedEventArgs e)
    {
        if (CategoryFromSender(sender) is not { } group) return;
        _viewModel.ToggleCategoryCollapsed(group);
        BringCategoryIntoView(group);
    }

    /// <summary>展开/收起后把分类标题滚动回可见区域，避免列表停留在错位的位置。</summary>
    private void BringCategoryIntoView(ModCategoryGroup group)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { ActiveList.ScrollIntoView(group); }
            catch { /* 列表布局尚未完成时忽略 */ }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ScrollActiveToTop()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                if (ActiveList.Items.Count > 0) ActiveList.ScrollIntoView(ActiveList.Items[0]);
            }
            catch { }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void AddCategory_Click(object sender, RoutedEventArgs e)
    {
        var name = DialogService.Prompt("新建分类", "输入新的分类名称：", "新分类");
        if (string.IsNullOrWhiteSpace(name)) return;
        var group = _viewModel.AddCategory(name);
        if (group is not null) BringCategoryIntoView(group);
    }

    private void RenameCategory_Click(object sender, RoutedEventArgs e)
    {
        if (CategoryFromSender(sender) is not { } group) return;
        var name = DialogService.Prompt("重命名分类", "输入新的分类名称：", group.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        _viewModel.RenameCategory(group, name);
    }

    private void DeleteCategory_Click(object sender, RoutedEventArgs e)
    {
        if (CategoryFromSender(sender) is not { } group || group.IsUncategorized) return;
        if (!DialogService.Confirm("删除分类",
                $"确定删除分类「{group.Name}」吗？\n其中的 {group.Count} 个 Mod 会移动到“未分类”。", "删除", "取消", DialogIcon.Warning))
            return;
        _viewModel.DeleteCategory(group);
    }

    private void MoveCategoryUp_Click(object sender, RoutedEventArgs e)
    {
        if (CategoryFromSender(sender) is not { } group) return;
        _viewModel.MoveCategory(group, -1);
        BringCategoryIntoView(group);
    }

    private void MoveCategoryDown_Click(object sender, RoutedEventArgs e)
    {
        if (CategoryFromSender(sender) is not { } group) return;
        _viewModel.MoveCategory(group, 1);
        BringCategoryIntoView(group);
    }

    private void ToggleAllCategories_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ToggleAllCategories();
        ScrollActiveToTop();
    }

    private void AvailableList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        var container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        _dragItem = container?.DataContext is ModInfo mod ? mod : null;
    }

    private void AvailableList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem is not ModInfo mod) return;
        var position = e.GetPosition(null);
        if (Math.Abs(position.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragItem = null;
        var data = new DataObject("DDModTool.Mod", mod);
        DragDrop.DoDragDrop(AvailableList, data, DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void ActiveList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        var container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        _dragItem = container?.DataContext is ActiveModEntry entry ? entry : null;
    }

    private void ActiveList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem is not ActiveModEntry entry) return;
        var position = e.GetPosition(null);
        if (Math.Abs(position.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragItem = null;
        var data = new DataObject("DDModTool.Active", entry);
        try { DragDrop.DoDragDrop(ActiveList, data, DragDropEffects.Move); }
        finally { HideDropIndicator(); }
    }

    private void ActiveList_DragOver(object sender, DragEventArgs e)
    {
        var hasData = e.Data.GetDataPresent("DDModTool.Mod") || e.Data.GetDataPresent("DDModTool.Active");
        var target = hasData ? ResolveDropTarget(e.GetPosition(ActiveList)) : default;
        e.Effects = hasData && target.IsValid ? DragDropEffects.Move : DragDropEffects.None;
        if (e.Effects == DragDropEffects.Move) ShowDropIndicator(target.IndicatorY);
        else HideDropIndicator();
        e.Handled = true;
    }

    private void ActiveList_DragLeave(object sender, DragEventArgs e) => HideDropIndicator();

    private void ActiveList_QueryContinueDrag(object sender, QueryContinueDragEventArgs e)
    {
        if (e.EscapePressed) HideDropIndicator();
    }

    // ===================== 拖拽插入位置指示 =====================
    private InsertionAdorner? _dropAdorner;

    /// <summary>拖放目标：分类、分类内插入下标、插入线 Y 坐标。</summary>
    private readonly record struct ActiveDropTarget(ModCategoryGroup Group, int Index, double IndicatorY, bool IsValid);

    private void ShowDropIndicator(double y)
    {
        var layer = AdornerLayer.GetAdornerLayer(ActiveList);
        if (layer is null) return;
        if (_dropAdorner is null)
        {
            _dropAdorner = new InsertionAdorner(ActiveList);
            layer.Add(_dropAdorner);
        }
        _dropAdorner.UpdatePosition(y);
    }

    private void HideDropIndicator()
    {
        if (_dropAdorner is null) return;
        AdornerLayer.GetAdornerLayer(ActiveList)?.Remove(_dropAdorner);
        _dropAdorner = null;
    }

    private List<(ListBoxItem Container, object Item, double Top, double Bottom)> GetRealizedActiveRows()
    {
        var rows = new List<(ListBoxItem Container, object Item, double Top, double Bottom)>();
        for (var i = 0; i < ActiveList.Items.Count; i++)
        {
            if (ActiveList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            if (container.ActualHeight <= 0) continue;
            var top = container.TranslatePoint(new Point(0, 0), ActiveList).Y;
            var bottom = top + container.ActualHeight;
            if (bottom < 0 || top > ActiveList.ActualHeight) continue;
            rows.Add((container, container.DataContext, top, bottom));
        }
        return rows;
    }

    private ActiveDropTarget TargetBefore(object item, double indicatorY)
    {
        if (item is ModCategoryGroup header) return new ActiveDropTarget(header, 0, indicatorY, true);
        if (item is ActiveModEntry entry)
        {
            var group = entry.Category ?? _viewModel.UncategorizedGroup;
            var index = group.Mods.IndexOf(entry);
            return new ActiveDropTarget(group, index < 0 ? 0 : index, indicatorY, true);
        }
        return default;
    }

    private ActiveDropTarget TargetAfter(object item, double indicatorY)
    {
        if (item is ModCategoryGroup header) return new ActiveDropTarget(header, 0, indicatorY, true);
        if (item is ActiveModEntry entry)
        {
            var group = entry.Category ?? _viewModel.UncategorizedGroup;
            var index = group.Mods.IndexOf(entry);
            return new ActiveDropTarget(group, index < 0 ? group.Mods.Count : index + 1, indicatorY, true);
        }
        return default;
    }

    /// <summary>按几何位置解析拖放目标；行间空隙也能得到正确插入点，不会退回“列表末尾”。</summary>
    private ActiveDropTarget ResolveDropTarget(Point position)
    {
        if (position.X < 0 || position.Y < 0 ||
            position.X > ActiveList.ActualWidth || position.Y > ActiveList.ActualHeight)
            return default;

        // 滚动条上不接收拖放
        var hit = ActiveList.InputHitTest(position) as DependencyObject;
        if (FindAncestor<System.Windows.Controls.Primitives.ScrollBar>(hit) is not null)
            return default;

        var rows = GetRealizedActiveRows();
        if (rows.Count == 0)
        {
            var uncategorized = _viewModel.UncategorizedGroup;
            return new ActiveDropTarget(uncategorized, uncategorized.Mods.Count,
                ClampIndicatorY(ActiveList.ActualHeight - 2), true);
        }

        // 1. 指针落在某一行内部（标题行整体视为“该分类开头”）
        foreach (var row in rows)
        {
            if (position.Y < row.Top || position.Y > row.Bottom) continue;
            if (row.Item is ModCategoryGroup header)
                return new ActiveDropTarget(header, 0, ClampIndicatorY(row.Bottom), true);
            if (row.Item is ActiveModEntry entry)
            {
                var group = entry.Category ?? _viewModel.UncategorizedGroup;
                var index = group.Mods.IndexOf(entry);
                if (index < 0) index = 0;
                var after = position.Y > row.Top + (row.Bottom - row.Top) / 2;
                return new ActiveDropTarget(group,
                    Math.Clamp(after ? index + 1 : index, 0, group.Mods.Count),
                    ClampIndicatorY(after ? row.Bottom : row.Top), true);
            }
        }

        // 2. 指针在行间空隙：插入到下一行之前
        foreach (var row in rows)
        {
            if (row.Top <= position.Y) continue;
            return TargetBefore(row.Item, ClampIndicatorY(row.Top));
        }

        // 3. 指针在最后一行下方：追加到末尾
        var last = rows[^1];
        return TargetAfter(last.Item, ClampIndicatorY(last.Bottom));
    }

    private double ClampIndicatorY(double y) =>
        Math.Clamp(y, 2, Math.Max(2, ActiveList.ActualHeight - 2));

    private void ActiveList_Drop(object sender, DragEventArgs e)
    {
        HideDropIndicator();
        var target = ResolveDropTarget(e.GetPosition(ActiveList));
        if (!target.IsValid)
        {
            e.Handled = true;
            return;
        }

        if (e.Data.GetData("DDModTool.Mod") is ModInfo mod)
        {
            _viewModel.AddAvailableModsToGroup(new[] { mod }, target.Group, target.Index);
        }
        else if (e.Data.GetData("DDModTool.Active") is ActiveModEntry entry)
        {
            _viewModel.MoveActiveToCategory(entry, target.Group, target.Index);
            ActiveList.SelectedItem = entry;
            ActiveList.ScrollIntoView(entry);
        }
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private List<ModInfo> SelectedAvailableMods() =>
        AvailableList.SelectedItems.OfType<ModInfo>().ToList();

    private List<ActiveModEntry> SelectedActiveEntries() =>
        ActiveList.SelectedItems.OfType<ActiveModEntry>().ToList();

    // ===================== 右键菜单 =====================
    private void SaveBackup_Click(object sender, RoutedEventArgs e) => _viewModel.CreateBackupNow();

    private void SaveOpenFolder_Click(object sender, RoutedEventArgs e)
        => _viewModel.OpenFolder(_viewModel.SelectedSave?.FolderPath ?? _viewModel.Paths.SaveFileDirPath);

    private void AvailableAdd_Click(object sender, RoutedEventArgs e)
    {
        var mods = SelectedAvailableMods();
        if (mods.Count == 0 && _viewModel.SelectedAvailableMod is { } single) mods.Add(single);
        _viewModel.AddAvailableMods(mods);
    }

    private void AvailableOpenFolder_Click(object sender, RoutedEventArgs e)
        => _viewModel.OpenModFolder(_viewModel.SelectedAvailableMod);

    private void AvailableSteam_Click(object sender, RoutedEventArgs e)
        => _viewModel.OpenSteamPage(_viewModel.SelectedAvailableMod);

    private void AvailableCopy_Click(object sender, RoutedEventArgs e)
        => _viewModel.CopyIdentifier(_viewModel.SelectedAvailableMod);

    private void ActiveOpenFolder_Click(object sender, RoutedEventArgs e)
        => _viewModel.OpenModFolder(SelectedActiveEntries().FirstOrDefault() ?? _viewModel.SelectedActiveMod);

    private void ActiveSteam_Click(object sender, RoutedEventArgs e)
        => _viewModel.OpenSteamPage(SelectedActiveEntries().FirstOrDefault() ?? _viewModel.SelectedActiveMod);

    private void ActiveCopy_Click(object sender, RoutedEventArgs e)
        => _viewModel.CopyIdentifier(SelectedActiveEntries().FirstOrDefault() ?? _viewModel.SelectedActiveMod);

    // ===================== Toast =====================
    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBorder.Visibility = Visibility.Visible;
        ToastBorder.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));

        _toastTimer.Stop();
        _toastTimer.Tick -= ToastTimer_Tick;
        _toastTimer.Tick += ToastTimer_Tick;
        _toastTimer.Start();
    }

    private void ToastTimer_Tick(object? sender, EventArgs e)
    {
        _toastTimer.Stop();
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(320));
        fade.Completed += (_, _) => ToastBorder.Visibility = Visibility.Collapsed;
        ToastBorder.BeginAnimation(OpacityProperty, fade);
    }
}
