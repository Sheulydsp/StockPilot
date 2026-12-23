using SkiaSharp;
using StockPilot.Application.Products;

namespace StockPilot.Api.Contracts;

public sealed record CatalogInput(int? CategoryId, byte[]? Photo, bool RemovePhoto)
{
    public CatalogChange Prepare()
    {
        if (Photo == null) return new(CategoryId, null, RemovePhoto);
        if (RemovePhoto || Photo.Length is 0 or > 5_242_880)
            throw new ArgumentException("Choose one photo up to 5 MB.");
        using var stream = new MemoryStream(Photo);
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
            throw new ArgumentException("Choose a JPEG, PNG or WebP photo.");
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > 20_000_000 ||
            info.Width > 10000 || info.Height > 10000)
            throw new ArgumentException("Use a photo up to 20 megapixels and 10,000 pixels per side.");
        using var source = new SKBitmap(info.Width, info.Height);
        if (codec.GetPixels(source.Info, source.GetPixels()) != SKCodecResult.Success)
            throw new ArgumentException("Could not read this photo. Try another image.");
        var scale = Math.Min(1d, 960d / Math.Max(info.Width, info.Height));
        var width = Math.Max(1, (int)Math.Round(info.Width * scale));
        var height = Math.Max(1, (int)Math.Round(info.Height * scale));
        var origin = codec.EncodedOrigin;
        var swap = (int)origin >= 5;
        using var result = new SKBitmap(swap ? height : width, swap ? width : height);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.Translate(result.Width / 2f, result.Height / 2f);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.RotateDegrees(-90); break;
        }
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, SKRect.Create(-width/2f, -height/2f, width, height), new SKSamplingOptions(SKFilterMode.Linear));
        using var encoded = result.Encode(SKEncodedImageFormat.Jpeg, 86);
        return new(CategoryId, encoded.ToArray(), false);
    }
}
