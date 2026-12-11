using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace Captovix;
public partial class MainWindow
{
    private void LibraryThumb_Loaded(object sender,RoutedEventArgs e)=>RequestVisibleLibraryThumb(sender);
    private void LibraryThumb_ContextChanged(object sender,DependencyPropertyChangedEventArgs e)=>RequestVisibleLibraryThumb(sender);
    private void LibraryThumb_Hover(object sender,MouseEventArgs e)=>RequestVisibleLibraryThumb(sender);
    private void RequestVisibleLibraryThumb(object sender){if(_store!=null&&sender is Image{IsVisible:true,DataContext:MediaItem item}&&item.Thumbnail==null)_store.RequestThumbnail(item);}
}
