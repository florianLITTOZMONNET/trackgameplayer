using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace UI.Services;

public class AsyncImage : Image
{
    private static readonly HttpClient _http = new();
    private static readonly ConcurrentDictionary<string, Bitmap> _cache = new();
    private static readonly SemaphoreSlim _gate = new(6);   // max parallel downloads

    public static readonly StyledProperty<string?> UrlProperty =
        AvaloniaProperty.Register<AsyncImage, string?>(nameof(Url));

    public static readonly StyledProperty<int> DecodeWidthProperty =
        AvaloniaProperty.Register<AsyncImage, int>(nameof(DecodeWidth), 0);

    public string? Url
    {
        get => GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    /// <summary>Decode the bitmap at this pixel width (saves memory). 0 = full size.</summary>
    public int DecodeWidth
    {
        get => GetValue(DecodeWidthProperty);
        set => SetValue(DecodeWidthProperty, value);
    }

    private int _version;

    static AsyncImage()
    {
        UrlProperty.Changed.AddClassHandler<AsyncImage>((img, _) => img.LoadImage());
    }

    private async void LoadImage()
    {
        var url = Url;
        var version = ++_version;
        Source = null;
        if (string.IsNullOrEmpty(url)) return;

        if (_cache.TryGetValue(url, out var cached))
        {
            Source = cached;
            return;
        }

        try
        {
            byte[] bytes;
            await _gate.WaitAsync();
            try
            {
                if (version != _version) return;   // row was recycled while waiting
                bytes = await _http.GetByteArrayAsync(url);
            }
            finally { _gate.Release(); }

            using var ms = new MemoryStream(bytes);
            var bmp = DecodeWidth > 0 ? Bitmap.DecodeToWidth(ms, DecodeWidth) : new Bitmap(ms);
            _cache[url] = bmp;

            if (version == _version) Source = bmp;
        }
        catch
        {
            if (version == _version) Source = null;
        }
    }
}