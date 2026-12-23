using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

class SamSetup : Form
{
    static readonly string InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SAM3");
    static readonly string AppExe = Path.Combine(InstallDir, "SamCut.exe");
    static readonly string LegacyExe = Path.Combine(InstallDir, "SAM3 Video Desktop.exe");
    static readonly string Marker = Path.Combine(InstallDir, ".sam3-desktop-install");
    static readonly string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SAM3VideoDesktop";
    Label heading = new Label(), message = new Label();
    ProgressBar bar = new ProgressBar();
    Button action = new Button();
    bool working;

    [STAThread] static void Main(string[] args)
    {
        if (args.Length>0 && args[0]=="--uninstall") {
            if(!File.Exists(Marker)) return;
            string temp=Path.Combine(Path.GetTempPath(),"SAM3-Uninstall-"+Guid.NewGuid().ToString("N")+".exe");
            File.Copy(Application.ExecutablePath,temp);
            Process.Start(temp,"--remove");
            return;
        }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SamSetup(args.Length>0 && args[0]=="--remove"));
    }
    SamSetup(bool remove)
    {
        Text=remove ? "Uninstall SamCut" : "SamCut Setup";
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize=new Size(550,220); FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false; MinimizeBox=false; StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(29,32,39); ForeColor=Color.WhiteSmoke;
        heading.Text=remove ? "Uninstall SamCut" : "Installing SamCut";
        heading.Font=new Font("Segoe UI Semibold",18); heading.AutoSize=true; heading.Location=new Point(22,19);
        message.Font=new Font("Segoe UI",10); message.Location=new Point(24,66); message.Size=new Size(500,48);
        bar.Location=new Point(24,116); bar.Size=new Size(500,19);
        action.Location=new Point(394,159); action.Size=new Size(130,36); action.Text="Close"; action.Enabled=false;
        action.Click+=(s,e)=>Close();
        Controls.AddRange(new Control[]{heading,message,bar,action});
        FormClosing+=(s,e)=>{ if(working) e.Cancel=true; };
        Shown+=(s,e)=>{
            if(remove) {
                if(MessageBox.Show(this,"Remove the installed app and its bundled runtime? Your Results and Data folders will be kept.",
                    "Confirm uninstall",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) { Close(); return; }
                RunWork(Remove);
            } else if(File.Exists(Marker) && (File.Exists(AppExe) || File.Exists(LegacyExe))) {
                if(!File.ReadAllText(Marker).Contains("2.0") || !File.Exists(AppExe)) {
                    heading.Text="Updating SamCut"; RunWork(UpdateInstalled); return;
                }
                heading.Text="Already installed"; message.Text=InstallDir; bar.Value=100;
                action.Text="Open app"; action.Enabled=true;
                action.Click+=(a,b)=>{try{Process.Start(AppExe);}catch(Exception ex){MessageBox.Show(ex.Message);}};
            } else RunWork(Install);
        };
    }
    void Update(string text,int percent)
    {
        try { BeginInvoke((Action)(()=>{message.Text=text; bar.Value=Math.Max(0,Math.Min(100,percent));})); } catch {}
    }
    void UpdateInstalled()
    {
        string payload=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"payload.zip");
        if(!File.Exists(payload)) throw new Exception("Keep payload.zip next to the setup application.");
        string temp=Path.Combine(InstallDir,".update-"+Guid.NewGuid().ToString("N")+".exe");
        try {
            using(var zip=ZipFile.OpenRead(payload)) {
                var entry=zip.GetEntry("SamCut.exe");
                if(entry==null) throw new Exception("The package is missing the application.");
                entry.ExtractToFile(temp);
                var readme=zip.GetEntry("README.txt");
                if(readme!=null) using(var reader=new StreamReader(readme.Open()))
                    File.WriteAllText(Path.Combine(InstallDir,"README.txt"),reader.ReadToEnd());
            }
            try { if(File.Exists(AppExe)) File.Replace(temp,AppExe,null); else File.Move(temp,AppExe); }
            catch(IOException) { throw new Exception("Close SamCut and run Setup again."); }
            File.Copy(Application.ExecutablePath,Path.Combine(InstallDir,"Uninstall.exe"),true);
            string config=Application.ExecutablePath+".config";
            if(File.Exists(config)) File.Copy(config,Path.Combine(InstallDir,"Uninstall.exe.config"),true);
            File.WriteAllText(Marker,"SamCut 2.0");
            RegisterApp();
            if(File.Exists(LegacyExe)) { try { File.Delete(LegacyExe); } catch(IOException) {} }
        } finally { if(File.Exists(temp)) File.Delete(temp); }
        BeginInvoke((Action)(()=>{
            heading.Text="Update complete"; message.Text="Your videos and results have been kept.";
            action.Text="Open app";
            action.Click+=(s,e)=>{try{Process.Start(AppExe);}catch(Exception ex){MessageBox.Show(ex.Message);}};
        }));
    }
    void RunWork(Action work)
    {
        working=true;
        Task.Run(()=>{
            try { work(); BeginInvoke((Action)(()=>{
                working=false; bar.Value=100; action.Enabled=true;
            })); }
            catch(Exception ex) { BeginInvoke((Action)(()=>{
                working=false; heading.Text="Setup could not finish"; message.Text=ex.Message; action.Enabled=true;
            })); }
        });
    }
    void Install()
    {
        string payload=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"payload.zip");
        if(!File.Exists(payload)) throw new Exception("Keep payload.zip next to the setup application.");
        if(Directory.Exists(InstallDir)) throw new Exception("The installation folder already exists. Move it or uninstall the existing copy first.");
        Directory.CreateDirectory(Path.GetDirectoryName(InstallDir));
        string stage=Path.Combine(Path.GetDirectoryName(InstallDir),"s3-"+Guid.NewGuid().ToString("N").Substring(0,6));
        Directory.CreateDirectory(stage);
        try {
            long done=0,total=0;
            using(var zip=ZipFile.OpenRead(payload)) {
                foreach(var entry in zip.Entries) total+=entry.Length;
                byte[] buffer=new byte[1024*1024];
                string prefix=Path.GetFullPath(stage)+Path.DirectorySeparatorChar;
                int last=-1;
                foreach(var entry in zip.Entries) {
                    string dest=Path.GetFullPath(Path.Combine(stage,entry.FullName.Replace('/',Path.DirectorySeparatorChar)));
                    if(!dest.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) throw new Exception("Invalid package path.");
                    if(entry.FullName.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using(var input=entry.Open()) using(var output=File.Create(dest)) {
                        int n; while((n=input.Read(buffer,0,buffer.Length))>0) {
                            output.Write(buffer,0,n); done+=n;
                            int pct=total==0?0:(int)(done*98/total);
                            if(pct!=last) { last=pct; Update("Extracting the bundled runtime and model… "+pct+"%",pct); }
                        }
                    }
                }
            }
            if(!File.Exists(Path.Combine(stage,"SamCut.exe")) ||
               !File.Exists(Path.Combine(stage,"Runtime","ComfyUI","models","checkpoints","sam3.1_multiplex_fp16.safetensors")))
                throw new Exception("The package is missing the app or checkpoint.");
            File.Copy(Application.ExecutablePath,Path.Combine(stage,"Uninstall.exe"));
            string config=Application.ExecutablePath+".config";
            if(File.Exists(config)) File.Copy(config,Path.Combine(stage,"Uninstall.exe.config"));
            File.WriteAllText(Path.Combine(stage,".sam3-desktop-install"),"SamCut 2.0");
            Directory.Move(stage,InstallDir);
        } catch { if(Directory.Exists(stage)) Directory.Delete(stage,true); throw; }
        string warning="";
        try { RegisterApp();
        } catch(Exception ex) { warning=" Shortcut or uninstall registration failed: "+ex.Message; }
        BeginInvoke((Action)(()=>{
            heading.Text="Installation complete"; message.Text="Installed in "+InstallDir+warning;
            action.Text="Open app";
            action.Click+=(s,e)=>{try{Process.Start(AppExe);}catch(Exception ex){MessageBox.Show(ex.Message);}};
        }));
    }
    static void RegisterApp()
    {
            foreach(var folder in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}) {
                Shortcut(Path.Combine(Environment.GetFolderPath(folder),"SamCut.lnk"),AppExe,"");
                string old=Path.Combine(Environment.GetFolderPath(folder),"SAM3 Video Desktop.lnk");
                if(File.Exists(old)) File.Delete(old);
            }
            using(var key=Registry.CurrentUser.CreateSubKey(RegKey)) {
                key.SetValue("DisplayName","SamCut");
                key.SetValue("DisplayVersion","2.0");
                key.SetValue("DisplayIcon",AppExe);
                key.SetValue("InstallLocation",InstallDir);
                key.SetValue("UninstallString","\""+Path.Combine(InstallDir,"Uninstall.exe")+"\" --uninstall");
                key.SetValue("NoModify",1,RegistryValueKind.DWord); key.SetValue("NoRepair",1,RegistryValueKind.DWord);
            }
    }
    static void Shortcut(string link,string target,string args)
    {
        Type type=Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell=Activator.CreateInstance(type);
        dynamic shortcut=shell.CreateShortcut(link);
        shortcut.TargetPath=target; shortcut.Arguments=args; shortcut.WorkingDirectory=InstallDir;
        shortcut.Description="SamCut"; shortcut.Save();
    }
    void Remove()
    {
        if(!File.Exists(Marker)) throw new Exception("Installation marker missing.");
        Update("Removing the bundled application…",20);
        string runtime=Path.Combine(InstallDir,"Runtime");
        if(Directory.Exists(runtime)) Directory.Delete(runtime,true);
        foreach(string file in new[]{"SamCut.exe","SAM3 Video Desktop.exe","README.txt","Uninstall.exe","Uninstall.exe.config",".sam3-desktop-install"})
            if(File.Exists(Path.Combine(InstallDir,file))) File.Delete(Path.Combine(InstallDir,file));
        foreach(var folder in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}) {
            foreach(string name in new[]{"SamCut.lnk","SAM3 Video Desktop.lnk"}) {
                string link=Path.Combine(Environment.GetFolderPath(folder),name);
                if(File.Exists(link)) File.Delete(link);
            }
        }
        Registry.CurrentUser.DeleteSubKeyTree(RegKey,false);
        BeginInvoke((Action)(()=>{heading.Text="Uninstall complete"; message.Text="Results and Data were kept in "+InstallDir;}));
    }
}
