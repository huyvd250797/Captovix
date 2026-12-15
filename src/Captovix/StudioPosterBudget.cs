namespace Captovix;
internal static class StudioPosterBudget
{
    // At most 1080p preview; keep aspect ratio in the decoder, which fits this box.
    internal static (int Width,int Height) Size(double width,double height)
    {
        if(!double.IsFinite(width)||!double.IsFinite(height)||width<=0||height<=0)return (1280,720);
        double scale=Math.Min(1,Math.Min(1920/width,1080/height));
        return (Math.Clamp((int)Math.Ceiling(width*scale),320,1920),Math.Clamp((int)Math.Ceiling(height*scale),180,1080));
    }
}
