using System.Diagnostics;
using System.Reflection;
namespace AfroSoftware.Desktop;

internal static class Program
{
    [STAThread] static void Main(){ApplicationConfiguration.Initialize();Application.Run(new SuiteWindow());}
}
internal sealed partial class SuiteWindow:Form
{
    readonly FlowLayoutPanel cards=new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(20,2,20,20)};
    readonly Label status=new(){Dock=DockStyle.Bottom,Height=38,Padding=new(24,8,0,0),Text="Loading software…"};
    readonly NotifyIcon tray=new();
    readonly ToolTip locations=new();
    readonly CancellationTokenSource life=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=1000*60*60*4};
    readonly CheckBox updatesOnly=new(){Text="Updates only",AutoSize=true};
    readonly Button sync=new(){Text="Open DeskSync",AutoSize=true,Enabled=false};
    Product[] products=[];
    bool busy,exit;
    public SuiteWindow(){
        Text="AfroSoftware Suite";ClientSize=new(1030,748);MinimumSize=new(700,530);StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",10); BackColor=Color.FromArgb(245,248,248); Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var top=new Panel{Dock=DockStyle.Top,Height=164,BackColor=Color.FromArgb(16,49,47)};
        var brand=new PictureBox{Image=Portfolio.AppLogo("suite"),Location=new(23,18),Size=new(42,42),BackColor=Color.White,SizeMode=PictureBoxSizeMode.Zoom};
        brand.Disposed+=(_,_)=>brand.Image?.Dispose();
        var title=new Label{Text="AfroSoftware Suite",AutoSize=true,Location=new(75,16),Font=new Font("Segoe UI Semibold",22),ForeColor=Color.White};
        var desc=new Label{Text="Apps, websites and brand assets",AutoSize=true,Location=new(79,55),ForeColor=Color.FromArgb(177,219,207)};
        var refresh=new Button{Text="Check for updates",Size=new(148,34),Anchor=AnchorStyles.Top|AnchorStyles.Right};
        StyleButton(refresh);
        updatesOnly.ForeColor=Color.White;
        updatesOnly.Location=new(26,127);updatesOnly.CheckedChanged+=(_,_)=>RenderApps();
        sync.Location=new(154,121);
        StyleButton(sync);
        sync.Click+=(_,_)=>{
            var app=products.FirstOrDefault(p=>p.Id=="desksync");
            if(app!=null && Installations.Find(app)?.Executable is string exe)
                Process.Start(new ProcessStartInfo(exe){UseShellExecute=true});
        };
        locations.SetToolTip(sync,"Open DeskSync to see folder sync and deployment receipts.");
        top.Controls.AddRange([brand,title,desc,refresh,updatesOnly,sync]);
        AddDirectoryControls(top);
        void PositionRefresh(){refresh.Location=new(top.Width-226,23);}
        top.Resize+=(_,_)=>PositionRefresh();
        PositionRefresh();
        Controls.Add(cards);Controls.Add(status);Controls.Add(top);Controls.SetChildIndex(directoryBar,1);refresh.Click+=async(_,_)=>await RefreshApps(true);
        var menu=new ContextMenuStrip(); menu.Items.Add("Open Suite",null,(_,_)=>Reveal());menu.Items.Add("Check for updates",null,async(_,_)=>{Reveal();await RefreshApps(true);});
        menu.Items.Add("Quit",null,(_,_)=>{exit=true;Close();});tray.Icon=Icon;tray.Text=Text;tray.ContextMenuStrip=menu;tray.Visible=true;tray.DoubleClick+=(_,_)=>Reveal();
        Shown+=async(_,_)=>{RenderApps();await RefreshApps(false);timer.Start();};timer.Tick+=async(_,_)=>await RefreshApps(false);
        FormClosing+=(_,e)=>{if(!exit && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}else{life.Cancel();timer.Stop();tray.Dispose();}};
        cards.Resize+=(_,_)=>{if(section!=SuiteSection.Logos)foreach(Control c in cards.Controls)c.Width=RowWidth;};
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
            RenderDirectory();
            var deskSync=products.FirstOrDefault(p=>p.Id=="desksync");
            sync.Enabled=deskSync!=null && Installations.Find(deskSync)?.Executable!=null;
            var available = products.Count(p => p.Id != "suite" && Installations.Find(p)?.HasUpdate(p) == true);
            status.Text="Signed catalog checked "+DateTime.Now.ToShortTimeString()+$" · {available} update{(available==1?"":"s")} available";
            if(await ReleaseChannel.CheckSelf(this,"suite",Assembly.GetExecutingAssembly().GetName().Version!,false,life.Token,products)){exit=true;Close();}
        }catch(Exception e){if(!IsDisposed)status.Text="Could not refresh · "+e.Message;}
        finally{busy=false;if(!IsDisposed)updatesOnly.Enabled=true;}
    }
    void RenderApps(){
        if(section!=SuiteSection.Apps)return;
        cards.SuspendLayout();
        try{
            ResetShelf(false);
            var visible=products.Where(p=>p.Id!="suite" && Matches(p.Name,p.Description)).Where(p=>!updatesOnly.Checked ||
                Installations.Find(p)?.HasUpdate(p) == true).ToArray();
            foreach(var p in visible)AddCard(p);
            footer.Text=products.Length==0?"Fetching the signed Windows catalog…":$"{visible.Length} Windows apps";
        }finally{cards.ResumeLayout();}
    }
    void AddCard(Product p){
        var found=Installations.Find(p);var panel=Card(RowWidth,92);
        var logo=AddBrand(panel,Portfolio.AppLogo(p.Id),p.Name,12,17,53,53);
        var title=new LinkLabel{Text=p.Name,Location=new(79,10),AutoSize=true,Font=new Font(Font,FontStyle.Bold),
            LinkColor=Color.FromArgb(17,101,80),ActiveLinkColor=Color.FromArgb(20,70,58),LinkBehavior=LinkBehavior.HoverUnderline,
            AccessibleName=p.Name+" details"};
        title.LinkClicked+=(_,_)=>ShowAppDetails(p);
        panel.Controls.Add(title);
        var description=new Label{Text=p.Description,Height=21,AutoEllipsis=true,Location=new(80,37),ForeColor=Color.FromArgb(64,87,82)};
        panel.Controls.Add(description); panel.Resize+=(_,_)=>description.Width=Math.Max(180,panel.Width-310); description.Width=Math.Max(180,panel.Width-310);
        foreach (var target in new Control[]{panel,logo,description}) { target.Cursor=Cursors.Hand; target.Click+=(_,_)=>ShowAppDetails(p); }
        bool update = found?.HasUpdate(p) == true;
        var installedText = found?.IsWorkspace == true ? "Local LifeMan workspace" : found == null
            ? (string.IsNullOrEmpty(p.Url) ? "Awaiting Windows installer" : "Available " + p.Version)
            : (string.IsNullOrWhiteSpace(found.Version) ? "Installed · version unknown" : "Installed " + found.Version);
        if (update) installedText += " · Update to " + p.Version;
        panel.Controls.Add(new Label{Text=installedText,AutoSize=true,Location=new(80,62),ForeColor=Color.Teal});
        var button=new Button{Anchor=AnchorStyles.Top|AnchorStyles.Right,Size=new(112,34),Location=new(panel.Width-127,23)};
        bool current=found?.IsCurrent(p)==true;
        button.Text=current && found?.Executable!=null?"Open":found==null?"Install":current?"Reinstall":"Update";button.Enabled=!string.IsNullOrEmpty(p.Url)||found?.Executable!=null;
        var locate=new Button{Text=found?.IsWorkspace==true?"Open local":"Locate…",Anchor=AnchorStyles.Top|AnchorStyles.Right,Size=new(78,30),Location=new(panel.Width-214,25)};
        StyleButton(button,true); StyleButton(locate);
        locate.Visible=found?.IsWorkspace!=true || found.Executable!=null;
        locations.SetToolTip(locate,found?.Executable??"Find an existing installation");
        locate.Click+=async(_,_)=>{
            if(busy)return;
            if (found?.IsWorkspace == true)
            {
                try { found.Open(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,p.Name); }
                return;
            }
            using var dialog=new OpenFileDialog{Title="Locate "+p.Name,FileName=p.Executable,Filter=p.Name+"|"+p.Executable,CheckFileExists=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{Installations.Remember(p,dialog.FileName);await RefreshApps(false);}catch(Exception ex){MessageBox.Show(this,ex.Message,p.Name);}
        };
        panel.Controls.Add(locate);
        button.Click+=async(_,_)=>{
            if(busy)return;
            if((current || p.Url=="")&&found?.Executable!=null){try{found.Open();}catch(Exception e){MessageBox.Show(this,e.Message,p.Name);}return;}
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
            finally{busy=false;if(!IsDisposed){if(!button.IsDisposed)button.Enabled=true;await RefreshApps(false);}}
        };panel.Controls.Add(button);cards.Controls.Add(panel);
    }
}

