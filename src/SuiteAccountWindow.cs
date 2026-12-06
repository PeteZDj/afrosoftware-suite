using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AfroSoftware.Desktop;

internal sealed class SuiteAccountWindow : Form
{
    internal const string Login = "https://afrosoftware.com/login";
    internal const string ProfileUrl = "https://afrosoftware.com/api/workspace/auth/me";
    static Task<CoreWebView2Environment>? sharedEnvironment;
    internal static Task<CoreWebView2Environment> ShareEnvironment() => sharedEnvironment ??= CoreWebView2Environment.CreateAsync(
        userDataFolder: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AfroSoftware", "Suite", "Account"));
    readonly WebView2 browser = new() { Dock = DockStyle.Fill };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 38, Padding = new Padding(14, 8, 0, 0), Text = "Opening AfroSoftware sign-in…" };
    readonly System.Windows.Forms.Timer refresh = new() { Interval = 4000 };
    readonly Action<SuiteProfile?> reportAccount;
    string? requestId;

    public SuiteAccountWindow(Action<SuiteProfile?> reportAccount)
    {
        this.reportAccount = reportAccount;
        Text = "AfroSoftware Account";
        ClientSize = new Size(920, 700);
        MinimumSize = new Size(630, 500);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(10, 6, 0, 0) };
        var login = new Button { Text = "Sign-in page", AutoSize = true };
        login.Click += (_, _) => browser.CoreWebView2?.Navigate(Login);
        var external = new Button { Text = "Open in default browser", AutoSize = true };
        external.Click += (_, _) => OpenExternal(Login);
        actions.Controls.AddRange([login, external]);
        Controls.Add(browser);
        Controls.Add(actions);
        Controls.Add(status);
        Shown += async (_, _) => await Initialize();
        refresh.Tick += async (_, _) => await CheckAccount();
        FormClosed += (_, _) => refresh.Dispose();
    }

    static bool OfficialOrigin(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var url) &&
        url.Scheme == Uri.UriSchemeHttps && url.Host == "afrosoftware.com" && url.IsDefaultPort && url.UserInfo.Length == 0;

    static void OpenExternal(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0)
            Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
    }

    async Task Initialize()
    {
        try
        {
            var environment = await ShareEnvironment();
            if (IsDisposed) return;
            await browser.EnsureCoreWebView2Async(environment);
            var core = browser.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.NavigationStarting += (_, args) =>
            {
                requestId = null;
                if (OfficialOrigin(args.Uri)) return;
                args.Cancel = true;
                if (args.IsUserInitiated) OpenExternal(args.Uri);
            };
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (args.IsUserInitiated) OpenExternal(args.Uri);
            };
            core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            core.WebMessageReceived += (_, args) =>
            {
                if (!OfficialOrigin(args.Source) || !OfficialOrigin(browser.Source?.AbsoluteUri)) return;
                try
                {
                    using var response = JsonDocument.Parse(args.WebMessageAsJson);
                    var result = response.RootElement;
                    if (requestId is null || result.GetProperty("requestId").GetString() != requestId) return;
                    requestId = null;
                    int code = result.GetProperty("status").GetInt32();
                    if (code == 401)
                    {
                        status.Text = "Sign in with your AfroSoftware account.";
                        reportAccount(null);
                    }
                    else if (code == 200 && result.TryGetProperty("user", out var user) && SuiteProfile.Parse(user) is { } profile)
                    {
                        status.Text = "Signed in · " + profile.Name;
                        reportAccount(profile);
                    }
                }
                catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException) { }
            };
            core.NavigationCompleted += async (_, args) => { if (args.IsSuccess) await CheckAccount(); };
            core.Navigate(Login);
            refresh.Start();
        }
        catch (Exception error) when (error is InvalidOperationException or WebView2RuntimeNotFoundException or IOException or System.Runtime.InteropServices.COMException)
        {
            if (!IsDisposed) status.Text = "The account window is unavailable. Use Open in default browser.";
        }
    }

    async Task CheckAccount()
    {
        if (IsDisposed || !OfficialOrigin(browser.Source?.AbsoluteUri)) return;
        requestId = Guid.NewGuid().ToString("N");
        var nonce = JsonSerializer.Serialize(requestId);
        try
        {
            await browser.CoreWebView2.ExecuteScriptAsync($$"""
                (async () => {
                    const requestId = {{nonce}};
                    try {
                        const response = await fetch('/api/workspace/auth/me', {cache:'no-store', credentials:'same-origin', redirect:'error'});
                        const user = response.ok ? (await response.json()).user : null;
                        const profile = user && {name:user.name,email:user.email,picture:user.picture};
                        window.chrome.webview.postMessage({requestId, status:response.status, user:profile});
                    } catch {}
                })();
                """);
        }
        catch (InvalidOperationException) { }
    }
}
