using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
namespace Captovix;
public partial class MainWindow
{
    private sealed class RecentItemsCollection:ObservableCollection<MediaItem>{
        public void ReplaceAll(IEnumerable<MediaItem> items){CheckReentrancy();Items.Clear();foreach(var item in items)Items.Add(item);OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Count)));OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));}
    }
    private readonly RecentItemsCollection _recentItems=new();
    private int _libraryRefreshHold;
    private MediaItem? _historyPin;
    private bool _smartLibraryOpen;
    private void RebuildRecent()
    {
        if(_store==null)return;var selected=Selected;var filtered=_store.Items.Where(LibraryMatch);
        bool searching=!string.IsNullOrWhiteSpace(SearchBox.Text)||_libraryFilter!=0||_collectionFilter.Length>0||_tagFilter.Length>0;
        var matches=filtered.OrderByDescending(i=>i.Pinned).ThenByDescending(i=>i.Created).ToList();
        var wanted=searching?matches:matches.Take(30).ToList();
        var pin=_historyPin??selected;if(!searching&&pin!=null&&matches.Contains(pin)&&!wanted.Contains(pin)){if(wanted.Count==30)wanted.RemoveAt(29);wanted.Add(pin);}
        if(_recentItems.SequenceEqual(wanted)){if(CountLabel!=null)CountLabel.Text=$"{wanted.Count}/{_store.Items.Count}";return;}
        bool changing=_changingSelection;_changingSelection=true;try{if(Math.Max(wanted.Count,_recentItems.Count)>100){_recentItems.ReplaceAll(wanted);}else{foreach(var old in _recentItems.Except(wanted).ToArray())_recentItems.Remove(old);for(int i=0;i<wanted.Count;i++){if(!_recentItems.Contains(wanted[i]))_recentItems.Insert(i,wanted[i]);else if(_recentItems.IndexOf(wanted[i])!=i)_recentItems.Move(_recentItems.IndexOf(wanted[i]),i);}}if(selected!=null&&wanted.Contains(selected)&&MediaList.ItemsSource!=null&&MediaList.SelectedItem==null)MediaList.SelectedItem=selected;if(CountLabel!=null)CountLabel.Text=$"{_recentItems.Count}/{_store.Items.Count}";}finally{_changingSelection=changing;}
    }
    private void OpenHistoryItem(MediaItem item){if(_busy||!FlushEdits())return;_historyPin=item;_libraryType=0;LibraryTypeFilter.SelectedIndex=0;_libraryFilter=0;_collectionFilter=_tagFilter="";SearchBox.Clear();RebuildRecent();RefreshLibrary();MediaList.SelectedItems.Clear();MediaList.SelectedItem=item;MediaList.ScrollIntoView(item);}
    private void Archive_Click(object sender,RoutedEventArgs e)
    {if(!RequireLicense())return;
        if(_busy||!FlushEdits())return;if(!FlushVideoProject())return;
        var library=new SmartLibraryWindow(_store,items=>DeleteMediaBatch(items),items=>OpenBatchExport(items),items=>CopyLibrarySelectionAsync(items),_retention.ProtectFavorites){Owner=this};
        library.OpenItem=OpenHistoryItem;
        library.OpenTrash=()=>OpenStorageTrash(library);
        _smartLibraryOpen=true;try{library.ShowDialog();}finally{_smartLibraryOpen=false;}RefreshLibrary();foreach(var item in _recentItems.Take(30))if(item.Thumbnail==null)_store.RequestThumbnail(item);
    }
}
