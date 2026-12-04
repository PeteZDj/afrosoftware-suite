using System.Diagnostics;
using System.Reflection;
namespace AfroSoftware.Desktop;

internal static class Program
{
    [STAThread] static void Main(){ApplicationConfiguration.Initialize();Application.Run(new SuiteWindow());}
}
internal sealed class SuiteWindow:Form
{
    readonly FlowLayoutPanel cards=new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(20,2,20,20)};
    readonly Label status=new(){Dock=DockStyle.Bottom,Height=38,Padding=new(24,8,0,0),Text="Loading software…"};
    readonly NotifyIcon tray=new();
    readonly ToolTip locations=new();
    readonly CancellationTokenSource life=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=1000*60*60*4};
    bool busy,exit;
    public SuiteWindow(){
        Text="AfroSoftware Suite";ClientSize=new(820,700);MinimumSize=new(650,470);StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",10); BackColor=Color.FromArgb(245,248,248); Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var top=new Panel{Dock=DockStyle.Top,Height=100,Padding=new(24,18,24,12)};
        var title=new Label{Text="AfroSoftware Suite",AutoSize=true,Location=new(24,15),Font=new Font("Segoe UI Semibold",23),ForeColor=Color.FromArgb(20,61,54)};
        var desc=new Label{Text="Your Windows applications",AutoSize=true,Location=new(27,62)};
        var refresh=new Button{Text="Check for updates",Size=new(158,36),Anchor=AnchorStyles.Top|AnchorStyles.Right};
        top.Controls.AddRange([title,desc,refresh]);top.Resize+=(_,_)=>refresh.Location=new(top.Width-182,30);
        Controls.Add(cards);Controls.Add(status);Controls.Add(top);refresh.Click+=async(_,_)=>await RefreshApps(true);
        var menu=new ContextMenuStrip(); menu.Items.Add("Open Suite",null,(_,_)=>Reveal());menu.Items.Add("Check for updates",null,async(_,_)=>{Reveal();await RefreshApps(true);});
        menu.Items.Add("Quit",null,(_,_)=>{exit=true;Close();});tray.Icon=Icon;tray.Text=Text;tray.ContextMenuStrip=menu;tray.Visible=true;tray.DoubleClick+=(_,_)=>Reveal();
        Shown+=async(_,_)=>{await RefreshApps(false);timer.Start();};timer.Tick+=async(_,_)=>await RefreshApps(false);
        FormClosing+=(_,e)=>{if(!exit && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}else{life.Cancel();timer.Stop();tray.Dispose();}};
        cards.Resize+=(_,_)=>{foreach(Control c in cards.Controls)c.Width=Math.Max(490,cards.ClientSize.Width-65);};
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
        if(busy)return;busy=true;
        try{
            var products=await ReleaseChannel.Read(life.Token);
            cards.SuspendLayout();
            try{while(cards.Controls.Count>0)cards.Controls[0].Dispose();foreach(var p in products.Where(p=>p.Id!="suite"))AddCard(p);}
            finally{cards.ResumeLayout();}
            status.Text="Last checked "+DateTime.Now.ToShortTimeString()+"  ·  Installers verified before launch";
            if(await ReleaseChannel.CheckSelf(this,"suite",Assembly.GetExecutingAssembly().GetName().Version!,false,life.Token)){exit=true;Close();}
        }catch(Exception e){if(!IsDisposed)status.Text="Could not refresh · "+e.Message;}
        finally{busy=false;}
    }
    void AddCard(Product p){
        var found=Installations.Find(p);var panel=new Panel{Width=Math.Max(490,cards.ClientSize.Width-65),Height=82,BackColor=Color.White,Margin=new(3,4,3,4)};
        panel.Controls.Add(new Label{AutoSize=true,Text=p.Name,Location=new(15,10),Font=new Font(Font,FontStyle.Bold)});
        panel.Controls.Add(new Label{Text=p.Description,Height=20,Width=360,AutoEllipsis=true,Location=new(15,34)});
        panel.Controls.Add(new Label{Text=found==null?(string.IsNullOrEmpty(p.Url)?"Awaiting Windows installer":"Available "+p.Version):"Installed "+found.Version,AutoSize=true,Location=new(15,55),ForeColor=Color.Teal});
        var button=new Button{Anchor=AnchorStyles.Top|AnchorStyles.Right,Size=new(112,34),Location=new(panel.Width-127,23)};
        bool current=found!=null && Version.TryParse(found.Version,out var v) && Version.TryParse(p.Version,out var latest)&&v>=latest;
        button.Text=current && found?.Executable!=null?"Open":found==null?"Install":current?"Reinstall":"Update";button.Enabled=!string.IsNullOrEmpty(p.Url)||found?.Executable!=null;
        var locate=new Button{Text="Locate…",Anchor=AnchorStyles.Top|AnchorStyles.Right,Size=new(78,30),Location=new(panel.Width-214,25)};
        locations.SetToolTip(locate,found?.Executable??"Find an existing installation");
        locate.Click+=async(_,_)=>{
            if(busy)return;
            using var dialog=new OpenFileDialog{Title="Locate "+p.Name,FileName=p.Executable,Filter=p.Name+"|"+p.Executable,CheckFileExists=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{Installations.Remember(p,dialog.FileName);await RefreshApps(false);}catch(Exception ex){MessageBox.Show(this,ex.Message,p.Name);}
        };
        panel.Controls.Add(locate);
        button.Click+=async(_,_)=>{
            if(busy)return;
            if((current || p.Url=="")&&found?.Executable!=null){Process.Start(new ProcessStartInfo(found.Executable){UseShellExecute=true});return;}
            busy=true;button.Enabled=false;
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
        };panel.Controls.Add(button);cards.Controls.Add(panel);
    }
}

