using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace DarkestDungeonModTool.App.Infrastructure;

/// <summary>
/// 支持单次 Reset 批量替换的 ObservableCollection，避免 100+ 项逐条 Add 导致 WPF 频繁重排卡顿。
/// </summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var item in items)
            Items.Add(item);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
