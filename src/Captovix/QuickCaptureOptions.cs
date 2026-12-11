namespace Captovix;
public sealed class QuickCaptureOptions
{
    public static readonly string[] Tools=["Rectangle","Ellipse","Arrow","Line","Freehand","Text","Callout","Highlight","Blur","Pixelate","Cover","Step","Color","Measure","Ocr","Pin"];
    public bool Enabled {get;set;}
    public bool RememberStyle {get;set;}=true;
    public string Color {get;set;}="#EF495B";
    public int Stroke {get;set;}=4;
    public string Position {get;set;}="Auto";
    public List<string> Order {get;set;}=[..Tools];
    public List<string> Hidden {get;set;}=[];
    public void Validate(){if((Color is not {Length:7}||Color[0]!='#'||!Color.AsSpan(1).ToString().All(Uri.IsHexDigit))||Stroke is <1 or >40||Position is not ("Auto" or "Top" or "Bottom" or "Right")||Order==null||Hidden==null||Order.Count!=Tools.Length||Order.Distinct().Count()!=Tools.Length||Order.Any(t=>!Tools.Contains(t))||Hidden.Any(t=>!Tools.Contains(t)))throw new System.IO.InvalidDataException("Cấu hình Quick Capture không hợp lệ.");}
}
