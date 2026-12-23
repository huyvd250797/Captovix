using System.Xml.Linq;
DirectoryInfo? root=new(AppContext.BaseDirectory);while(root!=null&&!File.Exists(Path.Combine(root.FullName,"src/Captovix/MainWindow.xaml")))root=root.Parent;
if(root==null)throw new Exception("Source root missing.");
var doc=XDocument.Load(Path.Combine(root.FullName,"src/Captovix/MainWindow.xaml"));XNamespace w="http://schemas.microsoft.com/winfx/2006/xaml/presentation",x="http://schemas.microsoft.com/winfx/2006/xaml";int n=0;
void Check(bool b,string s){if(!b)throw new Exception(s);n++;Console.WriteLine("PASS: "+s);}XElement Named(string name)=>doc.Descendants().Single(e=>(string?)e.Attribute(x+"Name")==name);
var stage=Named("SettingsStaging");var inspector=Named("InspectorPane");
Check(doc.Root!.Attribute("WindowState")?.Value=="Maximized","Editor default remains maximized");
Check(doc.Descendants(w+"Menu").Single().Elements(w+"MenuItem").Count()==6,"Six menu modules after removing Pixel menu");
Check(doc.Descendants(w+"MenuItem").Any(e=>e.Elements(w+"MenuItem").Any(child=>child.Elements(w+"MenuItem").Any())),"Menu exposes hierarchical submodules");
foreach(var name in new[]{"CaptureSettingsView","UpdatesExpander","MetadataSettingsView","DiagnosticsSettingsView"})Check(Named(name).Ancestors().Contains(stage)&&!Named(name).Ancestors().Contains(inspector),"System module belongs to modal staging, not inspector: "+name);
Check(stage.Attribute("Visibility")?.Value=="Collapsed","Unopened system controls consume no workspace area");
var tags=Named("ToolBox").Elements(w+"Button").Select(b=>(string?)b.Attribute("Tag")).ToArray();Check(tags.Count(t=>t=="Arrow")==1&&tags.Count(t=>t=="Shape")==1,"One arrow group and one shape group");Check(!tags.Intersect(new[]{"Line","Rectangle","Ellipse","Cover"}).Any(),"No duplicate line/frame/ellipse or Cover tool button");
Check(tags.Contains("PixelRectangle"),"Pixel selection enters from compact toolbar");
Check(Named("CalloutKindPicker").Attribute("Visibility")?.Value=="Collapsed"&&Named("CalloutKindPicker").Elements().Count()==10&&Named("CalloutTileGrid").Name==w+"WrapPanel","Ten callout styles use preview host, not visible combo");
Check(Named("ShapeArrowTip").Elements().Count()==5,"Arrow group includes headless line choice");
foreach(var name in new[]{"CaptureButton","RecordButton"})Check(Named(name).Attribute("Padding")?.Value=="6,3","Compact capture/record action: "+name);
Check(Named("MediaList").Attribute("SelectionChanged")?.Value=="Media_Changed"&&Named("MediaList").Attribute("VirtualizingPanel.IsVirtualizing")?.Value=="True","Library preserves selection routing and virtualization");
Check(Named("RestoreMediaButton").Attribute("Content")?.Value=="↶","Restore action is an icon at library footer");
Check(doc.Descendants().Where(e=>e.Attribute(x+"Name")!=null).Select(e=>e.Attribute(x+"Name")!.Value).Distinct().Count()==doc.Descendants().Count(e=>e.Attribute(x+"Name")!=null),"Named WPF controls are unique across editor and modal modules");
Check(Named("MediaList").Attribute("SelectionMode")?.Value=="Extended","Native Ctrl/Shift multi-selection enabled");
Check(Named("TileStar").Attribute("Visibility")?.Value=="Hidden"&&Named("TileDelete").Attribute("Visibility")?.Value=="Hidden","Tile actions hidden by default");
Check(Named("TileRoot").Parent!.Descendants(w+"Trigger").Any(e=>e.Attribute("Property")?.Value=="IsMouseOver"),"Tile actions reveal on hover");
Check(Named("CalloutOptions").Ancestors().Contains(Named("VisualStudioPanel")),"Callout shape gallery follows color in common visual panel");
Check(!Named("ObjectShadowPanel").Ancestors().Contains(Named("VisualStudioPanel"))&&Named("EditableObjectProperties").Descendants().ToList().IndexOf(Named("ObjectShadowPanel"))>Named("EditableObjectProperties").Descendants().ToList().IndexOf(Named("ShapeStudioPanel")),"Shadow follows shared shape/detail properties");
var themes=XDocument.Load(Path.Combine(root.FullName,"src/Captovix/Themes.xaml"));
// PART_Track is a template-local name, not a resource-dictionary-wide identifier.
XElement ExactlyOne(IEnumerable<XElement> candidates,string description)
{
    var matches=candidates.ToArray();
    if(matches.Length!=1)throw new InvalidOperationException($"{description}: expected exactly one, found {matches.Length}.");
    return matches[0];
}
XElement TemplateTrack(string targetType,string? styleKey)
{
    var style=ExactlyOne(themes.Root!.Elements(w+"Style").Where(e=>e.Attribute("TargetType")?.Value==targetType&&e.Attribute(x+"Key")?.Value==styleKey),$"Style {targetType}/{styleKey??"implicit"}");
    var template=ExactlyOne(style.Descendants(w+"ControlTemplate").Where(e=>e.Attribute("TargetType")?.Value==targetType),$"ControlTemplate {targetType}/{styleKey??"implicit"}");
    return ExactlyOne(template.Descendants(w+"Track").Where(e=>e.Attribute(x+"Name")?.Value=="PART_Track"&&e.Ancestors(w+"ControlTemplate").FirstOrDefault()==template),$"PART_Track in {targetType}/{styleKey??"implicit"}");
}
var track=TemplateTrack("ScrollBar",null);
Check(track.Attribute("Value")?.Value.Contains("Mode=TwoWay")==true&&track.Attribute("ViewportSize")!=null,"Scrollbar track explicitly synchronizes value and viewport");
var sliderTrack=TemplateTrack("Slider","PercentageSlider");
Check(sliderTrack.Attribute("Value")?.Value.Contains("Mode=TwoWay")==true&&sliderTrack.Attribute("ViewportSize")==null,"Percentage slider owns a separate track and synchronizes its value");
Check(Named("LibraryFooterRow").Name==w+"WrapPanel"&&Named("LibraryFooterRow").Elements(w+"Button").Where(e=>e.Attribute("Visibility")?.Value!="Collapsed").Select(e=>e.Attribute(x+"Name")?.Value).SequenceEqual(new[]{"LibraryNewButton","LibraryDeleteButton","ArchiveButton","LibraryLayoutButton"}),"Library adds compact new canvas within existing footer");
Check(Named("RestoreMediaButton").Ancestors().Contains(Named("LibraryMorePopup"))&&Named("BatchButton").Ancestors().Contains(Named("LibraryMorePopup")),"Legacy secondary controls retained without adding toolbar clutter");
Check(doc.Descendants(w+"MenuItem").Any(e=>e.Attribute("Click")?.Value=="ExtendCanvas_Click"),"Canvas extension has a discoverable menu command");
Check(Named("ExtendCanvasButton").Ancestors().Contains(Named("OverflowToolStaging"))&&!Named("ExtendCanvasButton").Ancestors().Contains(Named("LibraryMorePopup")),"Canvas command remains available through overflow, not media commands");
Check(!doc.Descendants(w+"MenuItem").Any(e=>e.Attribute("Click")?.Value is "Undo_Click" or "Redo_Click"),"Redundant Undo and Redo menu commands removed; toolbar and shortcuts preserved");
Check(Named("ObjectKeepRatio").Attribute("Checked")?.Value=="ObjectRatio_Changed"&&Named("ObjectKeepRatio").Attribute("Unchecked")?.Value=="ObjectRatio_Changed","Ratio setting drives both numeric and drag behavior");
Check(Named("ObjectX").Parent!.Element(w+"TextBlock")?.Attribute("Text")?.Value.Contains("canvas")==true,"Numeric position is clearly labeled in output canvas pixels");
Check(Named("InlineText").Attribute("Background")?.Value=="Transparent"&&Named("InlineText").Attribute("BorderThickness")?.Value=="0"&&Named("InlineText").Attribute("Style")?.Value=="{StaticResource InlineTextEditor}","Inline editing has no opaque input rectangle");
Check(Named("ImageScroll").Elements(w+"Border").Single().Attribute("Background")?.Value=="{DynamicResource Workspace}","Viewport gutter is plain workspace rather than checkerboard");
Check(doc.Descendants(w+"Menu").Single().Elements(w+"MenuItem").All(e=>e.Elements(w+"MenuItem").Any(child=>child.Elements(w+"MenuItem").Any())),"Every top menu exposes functional command groups");
Check(Named("TileRoot").Descendants(w+"TextBlock").Any(e=>e.Attribute("Text")?.Value=="{Binding CompactDetail}"),"Media cards use a compact detail line");


Check(Named("ToolBox").Elements(w+"Button").Select(e=>(string?)e.Attribute("Tag")??(string?)e.Attribute(x+"Name")).SequenceEqual(new[]{"Shape","Callout","Arrow","Text","Crop","Blur","PixelRectangle","Step","AssistButton","RecentStudioButton","StudioMoreButton"}),"V1.33 main tool order matches requested compact row");Check(!Named("ImageTools").Ancestors().Contains(Named("EditorPane")),"Tools no longer consume editor canvas rows");Check(inspector.Attribute("Grid.Row")?.Value=="2"&&inspector.Attribute("Grid.RowSpan")?.Value=="1"&&!inspector.Ancestors().Contains(Named("WorkspaceGrid")),"Properties stay below the full-width toolbar without overlap");Check(Named("CopyButton").Ancestors().Contains(stage)&&Named("ExportButton").Ancestors().Contains(stage),"Copy/export retain menu commands without toolbar buttons");

Check(doc.Descendants(w+"TextBlock").Any(e=>(string?)e.Attribute("Text")=="Captovix")&&doc.Descendants(w+"Image").Any(e=>((string?)e.Attribute("Source"))?.Contains("BrandMark")==true),"Branded logo/name restored in menu row");
Check(!doc.Descendants().Any(e=>e.Attribute("Click")?.Value is "Diagnostics_Click" or "PerformanceReport_Click" or "FidelityCheck_Click" or "TestGuide_Click"),"Developer diagnostics/test-guide entrypoints removed");
Check(Named("StudioHeader").Attribute("Visibility")?.Value=="Collapsed"&&Named("StudioSourcesPane").Attribute("Visibility")?.Value=="Collapsed"&&Named("StudioTimelineDock").Attribute("Visibility")?.Value=="Collapsed","Advanced Studio panels never occupy the ordinary editor");
Check(Named("StudioTimelineDock").Attribute("Grid.Row")?.Value=="2"&&Named("StudioTimelineDock").Attribute("Grid.ColumnSpan")?.Value=="3","Resizable Studio timeline spans the central workspace");
Check(Named("StudioInspectorTabs").Elements(w+"Button").Select(e=>e.Attribute("Tag")?.Value).SequenceEqual(new[]{"video","marks","audio","effects"}),"Inspector exposes four working section selectors");
Check(Named("VideoStudioTimeline").Name==w+"DockPanel"&&Named("VideoStripScroll").Parent==Named("VideoStudioTimeline"),"Timeline scrolling is constrained by its dock panel");
Check(Named("StudioDuplicateButton").Attribute("Click")?.Value=="VideoEdit_Click"&&Named("StudioDuplicateButton").Attribute("Tag")?.Value=="duplicate","Duplicate command reaches shared timeline transactions");
Check(Named("MorphingToggle").Ancestors().Contains(Named("EditorSettingsView"))&&!Named("MorphingToggle").Ancestors().Contains(Named("HotkeysSettingsView")),"Morphing belongs to editor behavior settings");
Check(Named("StudioLayerList").Attribute("SelectionChanged")?.Value=="StudioLayer_Changed","Independent layer selection reaches editor");
Check(Named("StudioTransition").Elements().Count()==4,"Four transition types are available");
Check(Named("VideoAudioLanePicker").Elements().Count()==5,"Narration is an independent fifth audio lane");
Console.WriteLine($"{n} shell layout structure checks passed; rendering still requires Windows.");
