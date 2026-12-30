using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
[assembly:AssemblyTitle("VMP Setup")]
[assembly:AssemblyProduct("Versatile Media Player")]
class Setup : Form {
    static readonly string Dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","VMP");
    static Stream Resource(string name) { return typeof(Setup).Assembly.GetManifestResourceStream(name); }
    readonly Label heading = new Label(), detail = new Label();
    readonly CheckBox option = new CheckBox();
    readonly Button next = new Button(), cancel = new Button();
    readonly ProgressBar bar = new ProgressBar();
    bool busy, done;
    [STAThread] static void Main() {
        bool first;
        using (var gate = new Mutex(true,@"Local\VMP.Setup",out first)) {
            if (!first) { MessageBox.Show("VMP Setup is already open."); return; }
            Application.EnableVisualStyles();
            Application.Run(new Setup());
        }
    }
    void Put(Control c,int x,int y,int w,int h,string text) {
        c.SetBounds(x,y,w,h); c.Text=text; Controls.Add(c);
    }
    Setup() {
        Text="VMP Setup"; Icon=new Icon(Resource("logo"),64,64);
        Font=new Font("Segoe UI",10); BackColor=Color.FromArgb(21,25,35); ForeColor=Color.White;
        ClientSize=new Size(568,354); StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
        var accent=Color.FromArgb(255,214,74);
        Put(new PictureBox { Image=System.Drawing.Icon.FromHandle(Icon.Handle).ToBitmap(), SizeMode=PictureBoxSizeMode.Zoom },28,23,60,60,"");
        Put(new Label { ForeColor=accent,Font=new Font(Font,FontStyle.Bold) },104,29,420,24,"VERSATILE MEDIA PLAYER");
        Put(new Label(),104,54,410,26,"Version "+Package.Version+"    /    Windows x64");
        heading.Font=new Font("Segoe UI",17,FontStyle.Bold);
        Put(heading,28,104,515,43,File.Exists(Path.Combine(Dest,"VMP.exe"))?"Update or repair VMP":"Install VMP");
        Put(detail,30,155,510,75,"For your Windows account only. Your library and default player settings stay unchanged.\r\n"+Dest);
        detail.ForeColor=Color.FromArgb(206,214,229);
        Put(option,30,233,480,32,"Create a desktop shortcut");
        Put(bar,30,240,508,12,""); bar.Visible=false;
        Put(cancel,282,291,114,39,"Cancel"); Put(next,408,291,130,39,"Install");
        cancel.FlatStyle=next.FlatStyle=FlatStyle.Flat; next.BackColor=accent;
        next.ForeColor=BackColor; next.FlatAppearance.BorderSize=0; cancel.FlatAppearance.BorderColor=Color.SlateGray;
        AcceptButton=next; CancelButton=cancel;
        cancel.Click+=delegate { Close(); }; next.Click+=Run;
        FormClosing+=delegate(object s,FormClosingEventArgs e){ e.Cancel=busy; };
        AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
    }
    async void Run(object sender,EventArgs args) {
        if (done) {
            if (option.Checked) try { Process.Start(new ProcessStartInfo(Path.Combine(Dest,"VMP.exe")){WorkingDirectory=Dest}); }
            catch(Exception ex) { MessageBox.Show(ex.Message); }
            Close(); return;
        }
        bool desktop=option.Checked;
        busy=true; next.Enabled=cancel.Enabled=option.Visible=false; bar.Visible=true; bar.Value=0;
        heading.Text="Installing VMP"; detail.Text="Checking the installation package...";
        IProgress<int> progress=new Progress<int>(delegate(int n) {
            bar.Value=n; detail.Text=n<95?"Installing player files...":"Adding VMP to Start and Open with...";
        });
        try {
            await Task.Run(()=>Install(desktop,progress));
            heading.Text="VMP is ready"; detail.Text="Find VMP in Start. To make it your default player, open Windows Settings > Apps > Default apps and search for VMP.";
            done=true; next.Text="Finish"; cancel.Visible=false; option.Text="Launch VMP"; option.Checked=true;
        } catch(Exception ex) {
            heading.Text="Setup could not finish"; detail.Text="Resolve the issue below and try again.";
            MessageBox.Show(this,ex.Message,"VMP Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning); next.Text="Retry";
        } finally { busy=false; bar.Visible=false; next.Enabled=cancel.Enabled=option.Visible=true; }
    }
    public static void Extract(string stage,IProgress<int> progress) {
        using(var input=Resource("payload"))
        using(var sha=SHA256.Create()) {
            if(BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=Package.Hash)
                throw new IOException("The package is damaged. Download VMP Setup again.");
            input.Position=0;
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read)) {
                int i=0;
                foreach(var item in zip.Entries) {
                    string name=item.FullName;
                    if(name=="Install VMP.cmd"||name=="install.ps1"||name=="register.ps1"||name=="uninstall.ps1") continue;
                    var file=Path.GetFullPath(Path.Combine(stage,name));
                    if(!file.StartsWith(stage+"\\",StringComparison.OrdinalIgnoreCase)) throw new IOException("Invalid package path");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    if(item.Name.Length>0) using(var src=item.Open()) using(var dst=File.Open(file,FileMode.CreateNew)) src.CopyTo(dst);
                    if(++i%10==0) progress.Report(93*i/zip.Entries.Count);
                }
            }
        }
        foreach(string script in new[]{"register.ps1","uninstall.ps1"})
            using(var src=Resource(script)) using(var dst=File.Create(Path.Combine(stage,script))) src.CopyTo(dst);
    }
    static void Install(bool desktop,IProgress<int> progress) {
        if(Process.GetProcessesByName("VMP").Length+Process.GetProcessesByName("VLCNext").Length>0)
            throw new IOException("Close VMP before installing.");
        string stage=Dest+".new-"+Guid.NewGuid().ToString("N"), old=Dest+".previous-"+Guid.NewGuid().ToString("N");
        bool update=Directory.Exists(Dest);
        if(update && ((File.GetAttributes(Dest)&FileAttributes.ReparsePoint)!=0 ||
            !File.Exists(Path.Combine(Dest,"VMP.exe")) || !File.Exists(Path.Combine(Dest,"uninstall.ps1"))))
            throw new IOException("Another folder already exists at "+Dest+". Move it before installing.");
        Directory.CreateDirectory(stage);
        try {
            Extract(stage,progress); progress.Report(95);
            if(update) Directory.Move(Dest,old);
            bool moved=false;
            try {
                Directory.Move(stage,Dest); moved=true;
                string ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
                var start=new ProcessStartInfo(ps,"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+Path.Combine(Dest,"register.ps1")+"\""+(desktop?" -DesktopShortcut":""));
                start.UseShellExecute=false; start.CreateNoWindow=true; start.RedirectStandardError=true; start.WorkingDirectory=Dest;
                using(var p=Process.Start(start)) {
                    string error=p.StandardError.ReadToEnd(); p.WaitForExit();
                    if(p.ExitCode!=0) throw new IOException("Windows registration failed. "+error);
                }
            } catch {
                if(moved) Directory.Move(Dest,stage);
                if(update) Directory.Move(old,Dest);
                throw;
            }
            if(update) try { Directory.Delete(old,true); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        } finally { if(Directory.Exists(stage)) Directory.Delete(stage,true); }
    }
}
