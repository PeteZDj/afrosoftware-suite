using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AfroSoftware.Desktop;

internal sealed partial class SuiteWindow
{
    enum SuiteSection { Apps, Mobile, Games, Websites, Logos, Account }
    const int LogosPerPage = 20;
    readonly Portfolio directory = Portfolio.Read();
    readonly Dictionary<SuiteSection,Button> tabs = new();
    readonly TextBox search = new() { PlaceholderText = "Search this section", AccessibleName = "Search this section" };
    readonly FlowLayoutPanel directoryBar = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(20, 3, 0, 0) };
    readonly Label footer = new() { AutoSize = true, Padding = new Padding(2, 5, 4, 0), ForeColor = Color.FromArgb(55, 92, 81) };
    readonly SemaphoreSlim images = new(5);
    CancellationTokenSource? pageImages;
    SuiteSection section;
    int logoPage;
    SuiteAccountWindow? account;
    SuiteProfile? profile;
    SuiteProfile? lifeManProfile;
    SuiteProfile? displayedProfile;
    bool displayedFromLifeMan;
    readonly ProfileButton profileButton = new() { Size = new Size(42, 42), Cursor = Cursors.Hand };
    readonly WebView2 accountProbe = new() { Visible = false, Size = new Size(1, 1), TabStop = false };
    CoreWebView2? profileWeb;
    DateTime lastProfileCheck;
    bool readingLifeManProfile;
    int profileRevision;
    int RowWidth => Math.Max(560, cards.ClientSize.Width - 58);

    void AddDirectoryControls(Panel top)
    {
        var bar = new FlowLayoutPanel { Location = new Point(20, 78), Size = new Size(620, 39), WrapContents = false };
        foreach (SuiteSection item in Enum.GetValues<SuiteSection>())
        {
            var tab = new Button { Text = item == SuiteSection.Mobile ? "Mobile Apps" : item.ToString(),
                Size = new Size(94, 32), Margin = new Padding(3, 0, 3, 0) };
            tab.Click += (_, _) => { section = item; logoPage = 0; if (search.TextLength > 0) search.Clear(); else RenderDirectory(); };
            bar.Controls.Add(tab);
            tabs.Add(item, tab);
        }
        search.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        search.Size = new Size(220, 29);
        search.TextChanged += (_, _) => { logoPage = 0; RenderDirectory(); };
        top.Controls.AddRange([bar, search]);
        profileButton.SetIdentity(null);
        locations.SetToolTip(profileButton, "Sign in to AfroSoftware");
        profileButton.Click += (_, _) => { section = SuiteSection.Account; RenderDirectory(); };
        top.Controls.AddRange([profileButton, accountProbe]);
        void PositionHeader()
        {
            search.Location = new Point(top.Width - 243, 124);
            profileButton.Location = new Point(top.Width - 65, 19);
        }
        top.Resize += (_, _) => PositionHeader();
        PositionHeader();
        Shown += async (_, _) => { RefreshLifeManProfile(); await InitializeProfileProbe(); };
        Activated += (_, _) => { CheckProfile(); RefreshLifeManProfile(); };
        Controls.Add(directoryBar);
        PaintTabs();
    }

    async Task InitializeProfileProbe()
    {
        try
        {
            var environment = await SuiteAccountWindow.ShareEnvironment();
            if (IsDisposed) return;
            await accountProbe.EnsureCoreWebView2Async(environment);
            profileWeb = accountProbe.CoreWebView2;
            profileWeb.Settings.AreHostObjectsAllowed = false;
            profileWeb.Settings.IsWebMessageEnabled = false;
            profileWeb.Settings.AreDevToolsEnabled = false;
            profileWeb.NavigationStarting += (_, args) => args.Cancel = args.Uri != SuiteAccountWindow.ProfileUrl;
            profileWeb.NavigationCompleted += async (_, args) =>
            {
                if (IsDisposed || account is { IsDisposed: false }) return;
                if (args.HttpStatusCode == 401) { SetProfile(null); return; }
                if (!args.IsSuccess || args.HttpStatusCode != 200 || profileWeb.Source != SuiteAccountWindow.ProfileUrl) return;
                try
                {
                    var revision = profileRevision;
                    var raw = await profileWeb.ExecuteScriptAsync("document.body.innerText");
                    if (IsDisposed || account is { IsDisposed: false } || revision != profileRevision || profileWeb.Source != SuiteAccountWindow.ProfileUrl) return;
                    using var data = JsonDocument.Parse(JsonSerializer.Deserialize<string>(raw) ?? "{}");
                    if (data.RootElement.TryGetProperty("user", out var user)) SetProfile(SuiteProfile.Parse(user));
                }
                catch (Exception error) when (error is JsonException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            };
            CheckProfile();
        }
        catch (Exception error) when (error is InvalidOperationException or WebView2RuntimeNotFoundException or IOException or System.Runtime.InteropServices.COMException) { }
    }

    void CheckProfile()
    {
        if (profileWeb is null || IsDisposed || account is { IsDisposed: false } ||
            DateTime.UtcNow - lastProfileCheck < TimeSpan.FromSeconds(15)) return;
        lastProfileCheck = DateTime.UtcNow;
        try { profileWeb.Navigate(SuiteAccountWindow.ProfileUrl); }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    void SetProfile(SuiteProfile? next)
    {
        if (IsDisposed || profile == next) return;
        profile = next;
        PaintProfile();
    }

    async void RefreshLifeManProfile()
    {
        if (IsDisposed || readingLifeManProfile) return;
        readingLifeManProfile = true;
        try
        {
            lifeManProfile = await LifeManDisplayProfile.Read(life.Token);
            if (!IsDisposed) PaintProfile();
        }
        catch (OperationCanceledException) when (life.IsCancellationRequested) { }
        finally { readingLifeManProfile = false; }
    }

    async void PaintProfile()
    {
        var next = profile ?? lifeManProfile;
        bool fromLifeMan = profile is null && next is not null;
        if (displayedProfile == next && displayedFromLifeMan == fromLifeMan) return;
        displayedProfile = next;
        displayedFromLifeMan = fromLifeMan;
        var revision = ++profileRevision;
        profileButton.SetIdentity(next);
        if (fromLifeMan) profileButton.AccessibleName = "LifeMan Google profile · Sign in to AfroSoftware Suite";
        locations.SetToolTip(profileButton, fromLifeMan ? "LifeMan Google profile · Suite signed out" :
            next?.Email is { Length: > 0 } email ? email : next?.Name ?? "Sign in to AfroSoftware");
        if (section == SuiteSection.Account) RenderAccount();
        if (next?.Picture is null) return;
        try
        {
            var image = await next.LoadPhoto(life.Token);
            if (IsDisposed || revision != profileRevision) image?.Dispose();
            else profileButton.SetPhoto(image);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { }
    }

    void RenderDirectory()
    {
        cards.SuspendLayout();
        directoryBar.SuspendLayout();
        try { RenderSection(); }
        finally { directoryBar.ResumeLayout(); cards.ResumeLayout(); }
    }

    void RenderSection()
    {
        PaintTabs();
        updatesOnly.Visible = section == SuiteSection.Apps;
        sync.Visible = section is SuiteSection.Apps or SuiteSection.Account;
        search.Visible = section != SuiteSection.Account;
        switch (section)
        {
            case SuiteSection.Apps: RenderApps(); break;
            case SuiteSection.Mobile: RenderProducts(directory.Mobile, "mobile apps"); break;
            case SuiteSection.Games: RenderProducts(directory.Games, "games"); break;
            case SuiteSection.Websites: RenderWebsites(); break;
            case SuiteSection.Logos: RenderLogos(); break;
            case SuiteSection.Account: RenderAccount(); break;
        }
    }

    void RenderProducts(PortfolioEntry[] entries, string sectionName)
    {
        ResetShelf(false);
        var visible = entries.Where(item => Matches(item.Name, item.Description, item.Category)).ToArray();
        footer.Text = $"{visible.Length} {sectionName}";
        foreach (var item in visible)
        {
            var panel = Card(RowWidth, 104);
            var art = AddBrand(panel, Portfolio.AppLogo(item.Id) ?? Portfolio.Thumbnail(item.Image), item.Name, 12, 14, 66, 66);
            if (art.Image is null && item.Image.Length > 0) FillImage(art, item.Image);
            panel.Controls.Add(CardTitle(item.Name, 91, 10));
            var description = new Label { Text = item.Description, Location = new Point(91, 34),
                AutoEllipsis = true, Height = 42, ForeColor = Color.FromArgb(64,87,82) };
            panel.Resize += (_, _) => description.Width = Math.Max(160, panel.Width - 256);
            description.Width = Math.Max(160, panel.Width - 256);
            panel.Controls.Add(description);
            if (!string.IsNullOrWhiteSpace(item.Category))
                panel.Controls.Add(new Label { Text = item.Category, AutoSize = true, Location = new Point(91, 77), ForeColor = Color.Teal });
            var open = LinkButton("Product page", item.Url, new Point(panel.Width - 135, 34), new Size(118, 34));
            open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            panel.Controls.Add(open);
            cards.Controls.Add(panel);
        }
    }

    void PaintTabs()
    {
        foreach (var (item, tab) in tabs)
        {
            bool current = section == item;
            StyleButton(tab, current);
            if (!current)
            {
                tab.BackColor = Color.FromArgb(29, 72, 67);
                tab.ForeColor = Color.White;
                tab.FlatAppearance.BorderSize = 0;
            }
            tab.AccessibleDescription = current ? "Current section" : "Open section";
        }
    }

    static void StyleButton(Button button, bool primary = false)
    {
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = primary ? Color.FromArgb(17, 101, 80) : Color.FromArgb(238, 247, 243);
        button.ForeColor = primary ? Color.White : Color.FromArgb(20, 70, 58);
        button.FlatAppearance.BorderColor = Color.FromArgb(160, 203, 189);
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.Cursor = Cursors.Hand;
    }

    bool Matches(params string?[] fields) => fields.Any(field => field?.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) == true);

    void ResetShelf(bool tiled)
    {
        pageImages?.Cancel();
        pageImages?.Dispose();
        pageImages = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        while (cards.Controls.Count > 0) cards.Controls[0].Dispose();
        directoryBar.Controls.Clear();
        directoryBar.Controls.Add(footer);
        cards.FlowDirection = tiled ? FlowDirection.LeftToRight : FlowDirection.TopDown;
        cards.WrapContents = tiled;
        cards.AutoScrollPosition = Point.Empty;
    }

    static Panel Card(int width, int height)
    {
        var card = new Panel { Width = width, Height = height, BackColor = Color.White, Margin = new Padding(3, 4, 8, 6) };
        card.Paint += (_, args) =>
        {
            using var edge = new Pen(Color.FromArgb(197, 217, 210));
            args.Graphics.DrawRectangle(edge, 0, 0, card.Width - 1, card.Height - 1);
        };
        return card;
    }
    Label CardTitle(string name, int x, int y) => new()
    {
        Text = name, AutoSize = true, Location = new Point(x, y), ForeColor = Color.FromArgb(23, 54, 49),
        Font = new Font(Font, FontStyle.Bold),
    };

    static PictureBox AddBrand(Panel card, Bitmap? picture, string name, int x, int y, int width, int height)
    {
        var brand = new PictureBox { Location = new Point(x, y), Size = new Size(width, height),
            SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(238, 247, 243), Image = picture, AccessibleName = name + " logo" };
        brand.Disposed += (_, _) => brand.Image?.Dispose();
        card.Controls.Add(brand);
        return brand;
    }

    async void FillImage(PictureBox box, string address)
    {
        var token = pageImages!.Token;
        try
        {
            var bitmap = await Portfolio.LoadLogo(address, box.Width * 2, box.Height * 2, images, token);
            if (token.IsCancellationRequested || box.IsDisposed) bitmap?.Dispose();
            else if (bitmap is not null) box.Image = bitmap;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { }
    }

    static void OpenLink(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0)
            Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
    }

    Button LinkButton(string label, string address, Point position, Size size)
    {
        var button = new Button { Text = label, Location = position, Size = size };
        StyleButton(button);
        button.Click += (_, _) => { try { OpenLink(address); } catch (Exception e) { MessageBox.Show(this, e.Message, label); } };
        return button;
    }

    void RenderWebsites()
    {
        ResetShelf(false);
        var extras = new[]
        {
            new PortfolioEntry("suite","AfroSoftware","Company home and product directory.","","https://afrosoftware.com/",null,null),
            new PortfolioEntry("todo-lifeman","Todo LifeMan","Tasks, lists and schedules.","https://afrosoftware.com/logos/collection/todo-lifeman/current-horizontal.png","https://todo.lifeman.xyz/everything",null,null),
        };
        var websites = directory.Websites.Concat(extras).OrderBy(site => site.Name).Where(site => Matches(site.Name,site.Url,site.Description));
        footer.Text = $"{websites.Count()} websites";
        foreach (var site in websites)
        {
            var panel = Card(RowWidth, 84);
            var picture = AddBrand(panel, Portfolio.AppLogo(site.Id) ?? Portfolio.Thumbnail(site.Image), site.Name, 12, 15, 54, 54);
            if (picture.Image is null) FillImage(picture, site.Image);
            panel.Controls.Add(CardTitle(site.Name, 80, 12));
            var domain = new Uri(site.Url).Host;
            var meta = new Label { Text = domain + "  ·  " + site.Description, Location = new Point(81, 41), AutoEllipsis = true, Height = 28 };
            panel.Controls.Add(meta); panel.Resize += (_, _) => meta.Width = Math.Max(170, panel.Width - 324); meta.Width = Math.Max(170, panel.Width - 324);
            var open = LinkButton("Open website", site.Url, new Point(panel.Width - 131, 23), new Size(116, 34));
            open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            panel.Controls.Add(open);
            if (site.Details is { } details)
            {
                var about = LinkButton("About", details, new Point(panel.Width - 215, 25), new Size(74, 30));
                about.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                panel.Controls.Add(about);
            }
            cards.Controls.Add(panel);
        }
    }

    void RenderLogos()
    {
        ResetShelf(true);
        var logos = directory.Logos.Where(logo => Matches(logo.Name,logo.Description)).ToArray();
        var pages = Math.Max(1, (logos.Length + LogosPerPage - 1) / LogosPerPage);
        logoPage = Math.Min(logoPage, pages - 1);
        footer.Text = $"{logos.Length} logos  ·  Page {logoPage + 1} of {pages}";
        AddPageButton("Previous", -1, logoPage > 0);
        AddPageButton("Next", 1, logoPage < pages - 1);
        directoryBar.Controls.Add(LinkButton("Official logo gallery", "https://afrosoftware.com/logos/", Point.Empty, new Size(155, 28)));
        foreach (var logo in logos.Skip(logoPage * LogosPerPage).Take(LogosPerPage))
        {
            var panel = Card(180, 126);
            var picture = AddBrand(panel, Portfolio.Thumbnail(logo.Image), logo.Name, 7, 7, 164, 62);
            if (picture.Image is null) FillImage(picture, logo.Image);
            var open = LinkButton(logo.Name, logo.Url, new Point(7, 76), new Size(164, 40));
            open.AccessibleDescription = "Open original logo";
            locations.SetToolTip(open, logo.Name);
            panel.Controls.Add(open);
            cards.Controls.Add(panel);
        }
    }

    void AddPageButton(string label, int delta, bool enabled)
    {
        var button = new Button { Text = label, Size = new Size(82, 28), Enabled = enabled };
        StyleButton(button);
        button.Click += (_, _) => { logoPage += delta; RenderLogos(); };
        directoryBar.Controls.Add(button);
    }

    void RenderAccount()
    {
        ResetShelf(false);
        footer.Text = "AfroSoftware Workspace";
        var panel = Card(RowWidth, 230);
        panel.Controls.Add(CardTitle(profile is null ? "AfroSoftware account" : profile.Name, 17, 16));
        panel.Controls.Add(new Label { Text = profile?.Email is { Length: > 0 } email ? email : lifeManProfile is not null ?
            "Showing your LifeMan Google photo. Sign in to connect your AfroSoftware account." :
            "Sign in to show your Google profile picture and open your workspaces.", AutoSize = true, Location = new Point(18, 47) });
        var signIn = new Button { Text = profile is null ? "Sign in" : "Open account", Size = new Size(120, 35), Location = new Point(18, 76) };
        StyleButton(signIn, true);
        signIn.Click += (_, _) =>
        {
            if (account is { IsDisposed:false }) { account.Activate(); return; }
            account = new SuiteAccountWindow(SetProfile);
            account.FormClosed += (_, _) => { lastProfileCheck = DateTime.MinValue; BeginInvoke(CheckProfile); };
            account.Show(this);
        };
        panel.Controls.Add(signIn);
        panel.Controls.Add(LinkButton("Sign in in browser", SuiteAccountWindow.Login, new Point(150, 76), new Size(155, 35)));
        panel.Controls.Add(CardTitle("Workspace shortcuts", 17, 128));
        panel.Controls.Add(new Label { Text = "Open your account in each workspace to check its sign-in and sync status.", AutoSize = true, Location = new Point(18, 151) });
        panel.Controls.Add(LinkButton("WorkGrids", "https://workgrids.xyz/", new Point(18, 177), new Size(100, 31)));
        panel.Controls.Add(LinkButton("LifeMan", "https://lifeman.xyz/", new Point(127, 177), new Size(100, 31)));
        panel.Controls.Add(LinkButton("Foodlog", "https://foodlog.xyz/app", new Point(235, 177), new Size(100, 31)));
        cards.Controls.Add(panel);
    }
}
