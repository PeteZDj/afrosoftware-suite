using System.Net.Http.Json;
using System.Text.Json;

namespace AfroSoftware.Desktop;

internal sealed partial class SuiteWindow
{
    void ShowAppDetails(Product product)
    {
        var installation = Installations.Find(product);
        using var details = new Form
        {
            Text = product.Name, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(690, 510),
            MinimumSize = new Size(520, 390), Font = Font, Icon = Icon, BackColor = Color.FromArgb(245,248,248),
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        details.FormClosed += (_, _) => stop.Cancel();
        var heading = new Panel { Dock = DockStyle.Top, Height = 150, BackColor = Color.White };
        AddBrand(heading, Portfolio.AppLogo(product.Id), product.Name, 19, 19, 65, 65);
        heading.Controls.Add(new Label { Text = product.Name, AccessibleName = product.Name, AutoSize = true,
            Location = new Point(100, 17), Font = new Font(Font.FontFamily, 18, FontStyle.Bold) });
        var description = new Label { Text = product.Description, Location = new Point(102, 54),
            Width = details.ClientSize.Width - 119, Height = 68 };
        heading.Resize += (_, _) => description.Width = Math.Max(160, heading.Width - 119);
        heading.Controls.Add(description);
        var installed = installation is { IsWorkspace: true } ? "Local workspace" :
            installation is null ? "Not installed" : $"Installed {installation.Version}";
        var available = string.IsNullOrEmpty(product.Url) ? "Windows installer pending" : $"Catalog version {product.Version}";
        heading.Controls.Add(new Label { Text = installed + "   ·   " + available, AutoSize = true,
            ForeColor = Color.Teal, Location = new Point(103, 124) });
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 55, Padding = new Padding(13, 8, 0, 0) };
        var back = new Button { Text = "Back to apps", Size = new Size(113, 35), DialogResult = DialogResult.Cancel };
        StyleButton(back);
        details.CancelButton = back;
        actions.Controls.Add(back);
        if (installation?.Executable is not null)
        {
            var open = new Button { Text = "Open app", Size = new Size(104, 35) };
            StyleButton(open, true);
            open.Click += (_, _) => { try { installation.Open(); } catch (Exception error) { MessageBox.Show(details, error.Message, product.Name); } };
            actions.Controls.Add(open);
        }
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 0) };
        var notesTitle = new Label { Text = "Release history", Dock = DockStyle.Top, Height = 29, Font = new Font(Font, FontStyle.Bold) };
        var notes = new RichTextBox { ReadOnly = true, DetectUrls = false, Dock = DockStyle.Fill,
            AccessibleName = "Release notes", BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
            Text = "Loading release notes…" };
        body.Controls.Add(notes);
        body.Controls.Add(notesTitle);
        details.Controls.Add(body);
        details.Controls.Add(actions);
        details.Controls.Add(heading);
        details.Shown += async (_, _) =>
        {
            CatalogApp? record;
            try { record = await ReadAppDetails(product.Id, stop.Token); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or JsonException)
            {
                if (!details.IsDisposed) notes.Text = "The release history is temporarily unavailable. " + available + ".";
                return;
            }
            if (details.IsDisposed) return;
            if (!string.IsNullOrWhiteSpace(record?.Description)) description.Text = record.Description;
            if (record is { Kind: "Software", Slug: { } slug } &&
                slug.Length > 0 && slug.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
                actions.Controls.Add(LinkButton("Product page", "https://afrosoftware.com/software/" + slug, Point.Empty, new Size(122, 35)));
            var releases = record?.Releases ?? [];
            if (releases.Length == 0)
            {
                notes.Text = available + ".\n\nNo release notes have been published for this app in the AfroSoftware catalog.";
                return;
            }
            notes.Clear();
            using var bold = new Font(notes.Font, FontStyle.Bold);
            foreach (var release in releases.OrderByDescending(r => string.Equals(r.Platform, "Windows", StringComparison.OrdinalIgnoreCase)))
            {
                notes.SelectionFont = bold;
                var build = string.IsNullOrWhiteSpace(release.Build) ? "" : $"   ·   Build {release.Build}";
                notes.AppendText($"{release.Platform}   ·   {release.Version}{build}\n");
                notes.SelectionFont = notes.Font;
                notes.AppendText((string.IsNullOrWhiteSpace(release.Notes) ? "No notes published for this release." : release.Notes.Trim()) + "\n\n");
            }
            notes.SelectionStart = 0;
            notes.ScrollToCaret();
        };
        details.ShowDialog(this);
    }

    static readonly HttpClient CatalogDetails = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 4 * 1024 * 1024,
    };
    CatalogApp[]? appDetails;
    DateTime appDetailsAt;

    async Task<CatalogApp?> ReadAppDetails(string id, CancellationToken token)
    {
        if (appDetails is null || DateTime.UtcNow - appDetailsAt >= TimeSpan.FromMinutes(10))
        {
            var result = await CatalogDetails.GetFromJsonAsync<PublicCatalog>("https://afrosoftware.com/api/catalog/products", token);
            appDetails = result?.Products ?? [];
            appDetailsAt = DateTime.UtcNow;
        }
        string slug = id == "lifeman" ? "lifeman-xyz" : id;
        return appDetails.FirstOrDefault(item => item.Slug == id || item.Slug == slug);
    }

    sealed record PublicCatalog(CatalogApp[] Products);
    sealed record CatalogApp(string Slug, string Kind, string Description, CatalogRelease[] Releases);
    sealed record CatalogRelease(string Platform, string Version, string? Build, string? Notes);
}
