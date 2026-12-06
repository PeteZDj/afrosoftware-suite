using System.Drawing.Drawing2D;
using System.Text.Json;

namespace AfroSoftware.Desktop;

internal sealed record SuiteProfile(string Name, string Email, Uri? Picture)
{
    static readonly HttpClient Photos = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 2 * 1024 * 1024,
    };

    public static SuiteProfile? Parse(JsonElement user)
    {
        if (user.ValueKind != JsonValueKind.Object) return null;
        var email = Read("email");
        var name = Read("name");
        if (name.Length == 0) name = email;
        if (name.Length == 0) return null;
        Uri? photo = null;
        if (Uri.TryCreate(Read("picture", 2048), UriKind.Absolute, out var url) &&
            url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && url.UserInfo.Length == 0 &&
            url.Host.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase))
            photo = url;
        return new(name, email, photo);

        string Read(string field, int limit = 256)
        {
            if (!user.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String) return "";
            string label = value.GetString()!.Trim();
            return label.Length <= limit ? label : "";
        }
    }

    public async Task<Bitmap?> LoadPhoto(CancellationToken stop)
    {
        if (Picture is null) return null;
        using var response = await Photos.GetAsync(Picture, stop);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType is not ("image/jpeg" or "image/png" or "image/gif")) return null;
        using var stream = await response.Content.ReadAsStreamAsync(stop);
        using var original = Image.FromStream(stream);
        if (original.Width > 2048 || original.Height > 2048) return null;
        int size = Math.Min(original.Width, original.Height);
        var photo = new Bitmap(96, 96);
        using var canvas = Graphics.FromImage(photo);
        canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
        canvas.DrawImage(original, new Rectangle(0, 0, 96, 96),
            new Rectangle((original.Width-size)/2, (original.Height-size)/2, size, size), GraphicsUnit.Pixel);
        return photo;
    }
}

internal sealed class ProfileButton : Button
{
    internal void SetPhoto(Bitmap? image)
    {
        photo?.Dispose();
        photo = image;
        Invalidate();
    }
    Bitmap? photo;
    string initials = "";

    public void SetIdentity(SuiteProfile? profile)
    {
        SetPhoto(null);
        initials = profile is null ? "" : string.Concat(profile.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Take(2).Select(part => char.ToUpperInvariant(part[0])));
        AccessibleName = profile is null ? "AfroSoftware account · Sign in" : "AfroSoftware account · " + profile.Name;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var canvas = args.Graphics;
        canvas.Clear(Parent?.BackColor ?? BackColor);
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = Rectangle.Inflate(ClientRectangle, -3, -3);
        using var mask = new GraphicsPath();
        mask.AddEllipse(bounds);
        var original = canvas.Save();
        canvas.SetClip(mask);
        using var fill = new SolidBrush(Color.FromArgb(29, 91, 76));
        canvas.FillEllipse(fill, bounds);
        if (photo is not null) canvas.DrawImage(photo, bounds);
        else if (initials.Length != 0)
            TextRenderer.DrawText(canvas, initials, Font, bounds, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        else
        {
            using var figure = new Pen(Color.White, 1.5f);
            canvas.DrawEllipse(figure, Width/2-4, Height/2-8, 8, 8);
            canvas.DrawArc(figure, Width/2-8, Height/2+3, 16, 10, 195, 150);
        }
        canvas.Restore(original);
        using var ring = new Pen(Focused ? Color.White : Color.FromArgb(146, 193, 176), Focused ? 2f : 1f);
        canvas.DrawEllipse(ring, bounds);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) photo?.Dispose();
        base.Dispose(disposing);
    }
}
