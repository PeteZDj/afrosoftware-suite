using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AfroSoftware.Desktop;

internal sealed record PortfolioEntry(string Id, string Name, string Description, string Image, string Url, string? Details, string? Category);
internal sealed record Portfolio(PortfolioEntry[] Logos, PortfolioEntry[] Websites, PortfolioEntry[] Games, PortfolioEntry[] Mobile)
{
    static readonly Assembly Resources = typeof(Portfolio).Assembly;
    static readonly HttpClient Images = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(9) };
    public static Portfolio Read()
    {
        using var stream = Resources.GetManifestResourceStream("portfolio.json")!;
        return JsonSerializer.Deserialize<Portfolio>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    public static Bitmap? AppLogo(string id)
    {
        using var stream = Resources.GetManifestResourceStream("brands." + id + ".png");
        if (stream is null) return null;
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    public static Bitmap? Thumbnail(string address)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address)));
        using var stream = Resources.GetManifestResourceStream("thumbnails." + key + ".png");
        if (stream is null) return null;
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    public static async Task<Bitmap?> LoadLogo(string address, int maxWidth, int maxHeight, SemaphoreSlim limiter, CancellationToken token)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var url) || url.Scheme != "https" ||
            url.Host != "afrosoftware.com" || !url.IsDefaultPort || url.UserInfo.Length != 0 ||
            !(url.AbsolutePath.StartsWith("/logos/") || url.AbsolutePath.StartsWith("/portfolio-media/"))) return null;
        await limiter.WaitAsync(token);
        try
        {
            using var response = await Images.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 3_000_000) return null;
            using var remote = await response.Content.ReadAsStreamAsync(token);
            using var data = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await remote.ReadAsync(buffer, token)) > 0)
            {
                if (data.Length + count > 3_000_000) return null;
                data.Write(buffer, 0, count);
            }
            data.Position = 0;
            using var source = Image.FromStream(data);
            var scale = Math.Min((double)maxWidth / source.Width, (double)maxHeight / source.Height);
            return new Bitmap(source, new Size(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale))));
        }
        finally { limiter.Release(); }
    }
}
