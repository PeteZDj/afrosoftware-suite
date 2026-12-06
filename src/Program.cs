using System.Diagnostics;
namespace AfroSoftware.Desktop;

internal static class Program
{
    [STAThread] static void Main(){ApplicationConfiguration.Initialize();Application.Run(new SuiteWindow());}
}
internal sealed class SuiteWindow:Form
{
    readonly Panel catalog = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
    readonly TableLayoutPanel cards = Column();
    readonly Label status = new() { AutoSize = true, Text = "Loading software…", Margin = Padding.Empty };
    readonly NotifyIcon tray=new();
    readonly ToolTip locations=new();
    readonly CancellationTokenSource life=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=1000*60*60*4};
    readonly CheckBox updatesOnly = new() { Text = "Updates only", AutoSize = true };
    readonly Button sync = ActionButton("Open DeskSync");
    static readonly Color Ink = Color.FromArgb(20, 61, 54);
    static readonly Color Muted = Color.FromArgb(70, 87, 87);
    static readonly Version SuiteVersion = typeof(SuiteWindow).Assembly.GetName().Version!;
    Product[] products=[];
    bool busy,exit;
    public SuiteWindow(){
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "AfroSoftware Suite";
        ClientSize = new Size(820, 720);
        MinimumSize = new Size(385, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(241, 246, 245);
        ForeColor = Ink;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        var shell = Column();
        shell.AutoSize = false;
        shell.Dock = DockStyle.Fill;
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var header = Column();
        header.Dock = DockStyle.Top;
        header.Padding = new Padding(20, 16, 16, 8);
        var title = new Label { Text = Text, AutoSize = true, Font = new Font("Segoe UI Semibold", 21), ForeColor = Ink, Margin = Padding.Empty };
        var description = new Label { Text = "Install and update your Windows apps", AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 4, 0, 10) };
        var refresh = ActionButton("Check for updates", primary: true);
        var toolbar = ActionRow(refresh, updatesOnly, sync);
        toolbar.Dock = DockStyle.Top;
        toolbar.WrapContents = true;
        updatesOnly.Margin = new Padding(6, 9, 9, 4);
        updatesOnly.CheckedChanged += (_, _) => RenderApps();
        refresh.Click += async (_, _) => await RefreshApps(true);
        sync.Enabled = false;
        sync.Click+=(_,_)=>{
            var app=products.FirstOrDefault(p=>p.Id=="desksync");
            if(app!=null && Installations.Find(app)?.Executable is string exe)
                Process.Start(new ProcessStartInfo(exe){UseShellExecute=true});
        };
        locations.SetToolTip(sync,"Open DeskSync to see folder sync and deployment receipts.");
        Append(header, title);
        Append(header, description);
        Append(header, toolbar);
        cards.Dock = DockStyle.Top;
        cards.Padding = new Padding(16, 1, 16, 12);
        catalog.Controls.Add(cards);
        var footer = ActionRow(status, new Label {
            AutoSize = true, Text = $"Version {SuiteVersion.ToString(3)}", ForeColor = Muted, Margin = new Padding(10, 0, 0, 0)
        });
        footer.Dock = DockStyle.Top;
        footer.WrapContents = true;
        footer.Padding = new Padding(20, 8, 12, 8);
        Append(shell, header);
        Append(shell, catalog);
        Append(shell, footer);
        Controls.Add(shell);
        WrapLabel(title, header);
        WrapLabel(description, header);
        WrapLabel(status, footer);

        var menu=new ContextMenuStrip(); menu.Items.Add("Open Suite",null,(_,_)=>Reveal());menu.Items.Add("Check for updates",null,async(_,_)=>{Reveal();await RefreshApps(true);});
        menu.Items.Add("Quit",null,(_,_)=>{exit=true;Close();});tray.Icon=Icon;tray.Text=Text;tray.ContextMenuStrip=menu;tray.Visible=true;tray.DoubleClick+=(_,_)=>Reveal();
        Shown+=async(_,_)=>{await RefreshApps(false);timer.Start();};timer.Tick+=async(_,_)=>await RefreshApps(false);
        FormClosing+=(_,e)=>{if(!exit && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}else{life.Cancel();timer.Stop();tray.Dispose();}};
    }
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var workArea = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, workArea.Width), Math.Min(Height, workArea.Height));
    }
    static TableLayoutPanel Column()
    {
        var column = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
            GrowStyle = TableLayoutPanelGrowStyle.AddRows, Margin = Padding.Empty
        };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return column;
    }
    static void Append(TableLayoutPanel column, Control control) =>
        column.Controls.Add(control, 0, column.RowCount++);

    static Button ActionButton(string text, bool primary = false)
    {
        var button = new Button {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 6, 3), Padding = new Padding(8, 4, 8, 4),
            FlatStyle = FlatStyle.Flat, ForeColor = primary ? Color.White : Ink,
            BackColor = primary ? Ink : Color.White
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(177, 198, 192);
        return button;
    }
    static FlowLayoutPanel ActionRow(params Control[] actions)
    {
        var row = new FlowLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Margin = Padding.Empty
        };
        row.Controls.AddRange(actions);
        return row;
    }
    static void WrapLabel(Label label, Control column)
    {
        void UpdateWidth()
        {
            var width = column.ClientSize.Width - column.Padding.Horizontal - label.Margin.Horizontal;
            if (width > 0 && width != label.MaximumSize.Width) label.MaximumSize = new Size(width, 0);
        }
        column.SizeChanged += (_, _) => UpdateWidth();
        label.ParentChanged += (_, _) => UpdateWidth();
        UpdateWidth();
    }
    Button CardButton(string text, bool primary = false)
    {
        var button = ActionButton(text, primary);
        button.Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(4),
            LogicalToDeviceUnits(8), LogicalToDeviceUnits(4));
        return button;
    }
    void AddAppCard(string title, string description, string? state, params Control[] actions)
    {
        var card = Column();
        card.ColumnCount = 2;
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.Dock = DockStyle.Top;
        card.Margin = new Padding(0, 0, 0, LogicalToDeviceUnits(7));
        card.Padding = new Padding(LogicalToDeviceUnits(13), LogicalToDeviceUnits(10),
            LogicalToDeviceUnits(13), LogicalToDeviceUnits(8));
        card.BackColor = Color.White;

        var details = Column();
        details.Dock = DockStyle.Top;
        var heading = new Label { Text = title, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = Padding.Empty };
        var detail = new Label { Text = description, AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 2, 0, 4) };
        Append(details, heading);
        Append(details, detail);
        WrapLabel(heading, details);
        WrapLabel(detail, details);
        if (state != null)
        {
            var installed = new Label { Text = state, AutoSize = true, ForeColor = Ink, Margin = new Padding(0, 0, 0, 4) };
            Append(details, installed);
            WrapLabel(installed, details);
        }
        var row = ActionRow(actions);
        row.Anchor = AnchorStyles.Right;
        card.RowCount = 1;
        card.Controls.Add(details, 0, 0);
        card.Controls.Add(row, 1, 0);
        bool stacked = false;
        void ArrangeActions()
        {
            var available = card.ClientSize.Width - card.Padding.Horizontal;
            var actionsWidth = row.GetPreferredSize(Size.Empty).Width;
            var shouldStack = available < actionsWidth + LogicalToDeviceUnits(190);
            if (stacked == shouldStack) return;
            stacked = shouldStack;
            card.SuspendLayout();
            if (stacked)
            {
                card.RowCount = 2;
                card.SetCellPosition(row, new TableLayoutPanelCellPosition(0, 1));
                card.SetColumnSpan(details, 2);
                card.SetColumnSpan(row, 2);
                row.WrapContents = true;
                row.Dock = DockStyle.Top;
            }
            else
            {
                card.SetColumnSpan(details, 1);
                card.SetColumnSpan(row, 1);
                card.SetCellPosition(row, new TableLayoutPanelCellPosition(1, 0));
                card.RowCount = 1;
                row.WrapContents = false;
                row.Dock = DockStyle.None;
                row.Anchor = AnchorStyles.Right;
            }
            card.ResumeLayout();
        }
        card.SizeChanged += (_, _) => ArrangeActions();
        Append(cards, card);
        ArrangeActions();
    }
    void Reveal(){Show();WindowState=FormWindowState.Normal;Activate();}
    static void ConfigureVoicePageUpdates() {
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VoicePage");
        Directory.CreateDirectory(folder);
        var path=Path.Combine(folder,"update-source.txt");
        if(File.Exists(path) && Uri.TryCreate(File.ReadAllText(path).Trim(),UriKind.Absolute,out var source) && source.Scheme==Uri.UriSchemeHttps)return;
        File.WriteAllText(path,"https://afrosoftware.com/downloads/voicepage/voicepage-release.json");
    }
    async Task RefreshApps(bool manual){
        if(busy)return;busy=true;updatesOnly.Enabled=false;
        try{
            products=await ReleaseChannel.Read(life.Token);
            RenderApps();
            var deskSync=products.FirstOrDefault(p=>p.Id=="desksync");
            sync.Enabled=deskSync!=null && Installations.Find(deskSync)?.Executable!=null;
            status.Text="Signed catalog checked "+DateTime.Now.ToShortTimeString();
            if(await ReleaseChannel.CheckSelf(this,"suite",SuiteVersion,false,life.Token,products)){exit=true;Close();}
        }catch(Exception e){if(!IsDisposed)status.Text="Could not refresh · "+e.Message;}
        finally{busy=false;if(!IsDisposed)updatesOnly.Enabled=true;}
    }
    void RenderApps(){
        cards.SuspendLayout();
        try{
            while(cards.Controls.Count>0)cards.Controls[0].Dispose();
            cards.RowStyles.Clear();
            cards.RowCount = 0;
            var visible=products.Where(p=>p.Id!="suite").Where(p=>!updatesOnly.Checked ||
                (Installations.Find(p) is Installation found && Version.TryParse(found.Version,out var installed) &&
                    Version.TryParse(p.Version,out var available) && installed<available && p.Url.Length>0)).ToArray();
            foreach(var p in visible)AddCard(p);
            if(updatesOnly.Checked && visible.Length==0)
            {
                var empty = new Label { Text = "No updates available for installed apps.", AutoSize = true, Margin = new Padding(6, 12, 0, 0) };
                Append(cards, empty);
                WrapLabel(empty, cards);
            }
            if(!updatesOnly.Checked){
                Append(cards, new Label { Text = "Web apps", AutoSize = true, Margin = new Padding(6, 12, 0, 6), Font = new Font(Font, FontStyle.Bold) });
                AddWebCard("Foodlog","Food diary, nutrition and Foody check-ins.","https://foodlog.xyz/app");
                AddWebCard("Todo LifeMan","Open tasks, smart lists and your daily plan.","https://todo.lifeman.xyz/everything");
            }
        }finally{cards.ResumeLayout();}
    }
    void AddWebCard(string title,string description,string url){
        var open = CardButton("Open website");
        open.Click+=(_,_)=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
        AddAppCard(title, description, null, open);
    }
    void AddCard(Product p){
        var found=Installations.Find(p);
        bool current=found!=null && Version.TryParse(found.Version,out var v) && Version.TryParse(p.Version,out var latest)&&v>=latest;
        var button = CardButton(current && found?.Executable != null ? "Open" :
            found == null ? "Install" : current ? "Reinstall" : "Update", primary: true);
        button.Enabled = !string.IsNullOrEmpty(p.Url) || found?.Executable != null;
        var locate = CardButton("Locate…");
        locations.SetToolTip(locate,found?.Executable??"Find an existing installation");
        locate.Click+=async(_,_)=>{
            if(busy)return;
            using var dialog=new OpenFileDialog{Title="Locate "+p.Name,FileName=p.Executable,Filter=p.Name+"|"+p.Executable,CheckFileExists=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{Installations.Remember(p,dialog.FileName);await RefreshApps(false);}catch(Exception ex){MessageBox.Show(this,ex.Message,p.Name);}
        };
        button.Click+=async(_,_)=>{
            if(busy)return;
            if((current || p.Url=="")&&found?.Executable!=null){Process.Start(new ProcessStartInfo(found.Executable){UseShellExecute=true});return;}
            busy=true;button.Enabled=false;updatesOnly.Enabled=false;
            try{
                var file=await ReleaseChannel.Download(p,new Progress<int>(pc=>status.Text=$"Downloading {p.Name} · {pc}%"),life.Token);
                status.Text="Waiting for "+p.Name+" setup";
                using var proc=ReleaseChannel.Install(file);
                if(proc!=null){
                    await proc.WaitForExitAsync(life.Token);
                    if(proc.ExitCode==0 && p.Id=="voicepage" && Installations.Find(p)!=null)ConfigureVoicePageUpdates();
                }
            }catch(Exception e){if(!IsDisposed)MessageBox.Show(this,e.Message,p.Name);}
            finally{busy=false;if(!IsDisposed){button.Enabled=true;await RefreshApps(false);}}
        };
        var state = found == null ? (string.IsNullOrEmpty(p.Url) ? "Awaiting Windows installer" : "Available " + p.Version)
            : "Installed " + found.Version;
        AddAppCard(p.Name, p.Description, state, button, locate);
    }
}

