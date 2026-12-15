using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Captovix;
internal static class ProfessionalControls
{
    internal const double FieldHeight=36;
    internal static void Field(Control c)
    {
        c.Height=FieldHeight;c.MinHeight=FieldHeight;c.Margin=new Thickness(0);c.Padding=new Thickness(8,4,8,4);
        c.VerticalContentAlignment=VerticalAlignment.Center;c.HorizontalAlignment=HorizontalAlignment.Stretch;c.FontSize=13;
    }
    internal static void NormalizeSettings(FrameworkElement root)
    {
        // Preserve explicit dimensions for specialist previews, multi-line fields and custom controls.
        foreach(var c in Logical(root).OfType<Control>()){
            if(c is Button b && double.IsNaN(b.Height)){b.MinHeight=Math.Max(b.MinHeight,FieldHeight);b.Padding=new Thickness(10,5,10,5);b.Margin=new Thickness(4);}
            else if(c is ComboBox cb){if(double.IsNaN(cb.Height)||cb.Height<36)cb.Height=FieldHeight;cb.MinHeight=Math.Max(cb.MinHeight,FieldHeight);cb.VerticalContentAlignment=VerticalAlignment.Center;cb.Margin=new Thickness(4);cb.FontSize=13;}
            else if(c is TextBox tb){
                if (!tb.AcceptsReturn && tb.ReadLocalValue(FrameworkElement.StyleProperty)==DependencyProperty.UnsetValue &&
                    (root.TryFindResource("SettingsTextField")??Application.Current?.TryFindResource("SettingsTextField")) is Style style) tb.Style=style;
                tb.FontSize=14;tb.FontFamily=new FontFamily("Segoe UI");tb.Padding=new Thickness(9,4,9,4);tb.VerticalContentAlignment=VerticalAlignment.Center;
                // Use natural measurement, especially for wrapped URLs and fields with larger minimum height.
                tb.Height=double.NaN;tb.MinHeight=Math.Max(FieldHeight,tb.MinHeight);if(tb.MaxHeight<tb.MinHeight)tb.MaxHeight=tb.MinHeight;tb.Margin=new Thickness(4);
                tb.SetResourceReference(Control.ForegroundProperty,"Text");tb.SetResourceReference(TextBox.CaretBrushProperty,"Text");
            }
            else if(c is CheckBox check && Equals(check.Style,root.TryFindResource("SettingsToggle")??Application.Current?.TryFindResource("SettingsToggle"))){check.MinHeight=36;check.Margin=new Thickness(4,3,4,3);}
        }
    }
    internal static IEnumerable<DependencyObject> Logical(DependencyObject root){foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){yield return child;foreach(var next in Logical(child))yield return next;}}
    internal static void IconOnly(Button button, bool fixedWhite=false)
    {
        button.Style=null;button.Width=40;button.Height=36;button.MinHeight=36;button.Padding=new Thickness(0);button.Margin=new Thickness(3);button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);
        button.ClearValue(Control.ForegroundProperty);var style=new Style(typeof(Button));style.Setters.Add(new Setter(Control.ForegroundProperty,fixedWhite?(object)Brushes.White:new DynamicResourceExtension("Text")));button.Style=style;
        var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(cp);
        var template=new ControlTemplate(typeof(Button)){VisualTree=border};
        foreach(var property in new[]{UIElement.IsMouseOverProperty,UIElement.IsKeyboardFocusedProperty}){var trigger=new Trigger{Property=property,Value=true};trigger.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("AccentText")));template.Triggers.Add(trigger);}
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.4));template.Triggers.Add(disabled);button.Template=template;
    }
}
