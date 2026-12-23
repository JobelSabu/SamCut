using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class SamVideoDesktop : Form
{
    TextBox root = new TextBox(), video = new TextBox(), prompt = new TextBox(), log = new TextBox(), output = new TextBox();
    ComboBox model = new ComboBox();
    NumericUpDown threshold = new NumericUpDown(), iterations = new NumericUpDown(), fps = new NumericUpDown();
    Button run = new Button(), cancel = new Button(), open = new Button();
    Label status = new Label();
    ProgressBar progress = new ProgressBar();
    Process backend;
    int port;
    volatile bool stopping;
    bool busy;
    string activeOutput, activeRoot;
    static readonly string AppFolder = AppDomain.CurrentDomain.BaseDirectory;
    readonly string data = Path.Combine(AppFolder, "Data");
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    string DefaultRoot = Path.Combine(AppFolder, "Runtime");

    [STAThread] static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new SamVideoDesktop()); }
    readonly Color bg=Color.FromArgb(18,21,28), surface=Color.FromArgb(27,32,43), edge=Color.FromArgb(49,57,72);
    readonly Color muted=Color.FromArgb(157,170,192), ink=Color.FromArgb(233,237,246), accent=Color.FromArgb(104,99,239);
    PreviewView inputView=new PreviewView(), outputView=new PreviewView();
    Label inputName=new Label(), outputName=new Label();
    int inputGeneration, outputGeneration;
    MemoryStream inputStream, outputStream;

    SamVideoDesktop()
    {
        Text="SamCut"; Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Size=new Size(950,900); MinimumSize=new Size(650,550);
        StartPosition=FormStartPosition.CenterScreen; AutoScaleMode=AutoScaleMode.Dpi;
        BackColor=bg; ForeColor=ink; Font=new Font("Segoe UI",10);
        root.Text=DefaultRoot; output.Text=Path.Combine(AppFolder,"Results"); LoadSettings();

        var scroll=new Panel {Dock=DockStyle.Fill,AutoScroll=true,BackColor=bg};
        Controls.Add(scroll);
        var page=Grid(6); page.BackColor=bg;
        page.Padding=new Padding(12,8,12,18);
        int[] heights={58,360,210,360,145,55};
        foreach(int h in heights) page.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        scroll.Controls.Add(page);
        Action resizePage=()=>{
            int width=Math.Min(780,Math.Max(520,scroll.ClientSize.Width-32));
            page.Size=new Size(width,1220);
            page.Location=new Point(Math.Max(0,(scroll.ClientSize.Width-width)/2),scroll.AutoScrollPosition.Y);
            scroll.AutoScrollMinSize=new Size(0,1220);
        };
        scroll.Resize+=(s,e)=>resizePage(); resizePage();
        var header=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,Margin=new Padding(4,0,4,0)};
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,48)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var brand=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(0,5,6,5)};
        using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("SamCutLogo.png"))
        using(var image=Image.FromStream(stream)) brand.Image=new Bitmap(image);
        header.Controls.Add(brand,0,0);
        header.Controls.Add(new Label {Text="SamCut  /  Video Studio",Font=new Font("Segoe UI Semibold",17),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},1,0);
        var settings=MakeButton("Settings",false); settings.Width=95; settings.Anchor=AnchorStyles.Right;
        settings.Click+=(s,e)=>ShowSettings(); header.Controls.Add(settings,2,0); page.Controls.Add(header,0,0);
        var left=PreviewCard("1. Input video",inputName,inputView,"Upload video",PickVideo);
        var right=PreviewCard("3. Generated output",outputName,outputView,"Open results",OpenResults);
        page.Controls.Add(left,0,1); page.Controls.Add(right,0,3);
        inputName.Text="Choose a video or drop one here"; outputName.Text="Waiting for segmentation";
        video.TextChanged+=(s,e)=>{inputName.Text=Path.GetFileName(video.Text); LoadPreview(video.Text,true);};
        AllowDrop=true; left.AllowDrop=true; inputView.AllowDrop=true;
        DragEventHandler drag=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect=DragDropEffects.Copy;};
        DragEventHandler drop=(s,e)=>{var paths=e.Data.GetData(DataFormats.FileDrop) as string[]; if(paths!=null && paths.Length>0 && File.Exists(paths[0])) video.Text=paths[0];};
        foreach(Control c in new Control[]{this,left,inputView}) { c.DragEnter+=drag; c.DragDrop+=drop; }
        var promptCard=new Card(surface,edge) {Dock=DockStyle.Fill,Margin=new Padding(4,5,4,5),Padding=new Padding(14,10,14,10)};
        var promptLayout=Grid(4); promptLayout.Dock=DockStyle.Fill;
        promptLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,27));
        promptLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        promptLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
        promptLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
        promptLayout.Controls.Add(new Label {Text="2. Prompt & transformation",Font=new Font("Segoe UI Semibold",11),Dock=DockStyle.Fill},0,0);
        prompt.Text="head and hand"; prompt.Multiline=true; StyleText(prompt); prompt.Dock=DockStyle.Fill;
        promptLayout.Controls.Add(prompt,0,1);
        promptLayout.Controls.Add(new Label {Text="Describe the subject to isolate, such as person or bicycle.",ForeColor=muted,Font=new Font("Segoe UI",9),Dock=DockStyle.Fill},0,2);
        run.Text="Segment video"; StyleButton(run,true); run.Dock=DockStyle.Fill; promptLayout.Controls.Add(run,0,3);
        promptCard.Controls.Add(promptLayout); page.Controls.Add(promptCard,0,2);
        var advanced=new Card(surface,edge) {Dock=DockStyle.Fill,Margin=new Padding(4,5,4,5),Padding=new Padding(14,8,14,8)};
        var adv=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,RowCount=2};
        for(int i=0;i<3;i++) adv.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33.33f));
        adv.RowStyles.Add(new RowStyle(SizeType.Absolute,38)); adv.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var advHead=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2};
        advHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); advHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        advHead.Controls.Add(new Label {Text="4. Advanced options",Font=new Font("Segoe UI Semibold",11),ForeColor=ink,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
        var edit=MakeButton("Edit options",false); edit.Width=105; edit.Anchor=AnchorStyles.Right; edit.Click+=(s,e)=>ShowSettings();
        advHead.Controls.Add(edit,1,0); adv.Controls.Add(advHead,0,0); adv.SetColumnSpan(advHead,3);
        var fields=new[]{threshold,iterations,fps}; var labels=new[]{"Threshold","Refinement passes","Preview frames / sec"};
        for(int i=0;i<3;i++) {
            var field=Grid(2); field.Dock=DockStyle.Fill; field.Margin=new Padding(0,2,10,0);
            field.RowStyles.Add(new RowStyle(SizeType.Absolute,24)); field.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
            field.Controls.Add(new Label {Text=labels[i],ForeColor=muted,Dock=DockStyle.Fill,Font=new Font("Segoe UI",9)},0,0);
            fields[i].Dock=DockStyle.Fill; fields[i].BackColor=surface; fields[i].ForeColor=ink;
            field.Controls.Add(fields[i],0,1); adv.Controls.Add(field,i,1);
        }
        advanced.Controls.Add(adv); page.Controls.Add(advanced,0,4);
        var footer=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,Margin=new Padding(4,4,4,0)};
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        status.Text="Ready"; status.ForeColor=muted; status.Dock=DockStyle.Fill; status.TextAlign=ContentAlignment.MiddleLeft; status.AutoEllipsis=true;
        footer.Controls.Add(status,0,0);
        var activity=MakeButton("Activity",false); activity.Width=80;
        cancel.Text="Cancel"; cancel.Width=80; StyleButton(cancel,false); cancel.Enabled=false;
        activity.Anchor=AnchorStyles.Right; cancel.Anchor=AnchorStyles.Right;
        footer.Controls.Add(activity,1,0); footer.Controls.Add(cancel,2,0); page.Controls.Add(footer,0,5);
        progress.Style=ProgressBarStyle.Marquee; progress.Visible=false; progress.MarqueeAnimationSpeed=25;
        progress.Dock=DockStyle.Bottom; progress.Height=4; Controls.Add(progress); progress.BringToFront();
        log.Multiline=true; log.ReadOnly=true; log.ScrollBars=ScrollBars.Vertical; StyleText(log);
        activity.Click+=(s,e)=>ShowActivity();
        run.Click+=(s,e)=>StartJob();
        cancel.Click+=(s,e)=>{stopping=true; status.Text="Cancelling…";};
        threshold.DecimalPlaces=2; threshold.Increment=0.05M; threshold.Maximum=1; threshold.Value=0.5M;
        iterations.Minimum=0; iterations.Maximum=5; iterations.Value=2;
        fps.Minimum=1; fps.Maximum=120; fps.Value=6;
        FormClosing+=(s,e)=>{stopping=true; StopBackend();};
        RefreshModels();
    }
    static TableLayoutPanel Grid(int rows)
    {
        return new TableLayoutPanel {ColumnCount=1,RowCount=rows,Margin=new Padding(0),Padding=new Padding(0)};
    }
    void StyleText(TextBox t) {t.BackColor=Color.FromArgb(20,24,33); t.ForeColor=ink; t.BorderStyle=BorderStyle.FixedSingle; t.Font=new Font("Segoe UI",10);}
    void StyleButton(Button b,bool primary)
    {
        b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderColor=primary?accent:edge;
        b.BackColor=primary?accent:Color.FromArgb(36,43,57); b.ForeColor=ink;
        b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(121,116,255):Color.FromArgb(47,55,72);
        b.Margin=new Padding(4); b.Font=new Font("Segoe UI Semibold",10);
    }
    Button MakeButton(string text,bool primary) {var b=new Button {Text=text,Height=34}; StyleButton(b,primary); return b;}
    Control PreviewCard(string name,Label caption,PreviewView view,string button,Action action)
    {
        var card=new Card(surface,edge) {Dock=DockStyle.Fill,Padding=new Padding(13,10,13,10),Margin=new Padding(4,5,4,5)};
        var grid=Grid(4); grid.Dock=DockStyle.Fill;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,35));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,25));
        var head=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2};
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.Controls.Add(new Label {Text=name,Font=new Font("Segoe UI Semibold",11),ForeColor=ink,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
        var b=MakeButton(button,false); b.Width=110; b.Height=28; b.Anchor=AnchorStyles.Right; b.Click+=(s,e)=>action(); head.Controls.Add(b,1,0);
        grid.Controls.Add(head,0,0);
        view.Dock=DockStyle.Fill; view.BackColor=Color.FromArgb(8,10,14);
        view.Paint+=(s,e)=>{
            if(view.HasPreview) return;
            string text=name.StartsWith("1.")?"Drop a video here or select Upload video":"Your result will appear here";
            using(var font=new Font("Segoe UI",11)) TextRenderer.DrawText(e.Graphics,text,font,view.ClientRectangle,muted,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        };
        grid.Controls.Add(view,0,1);
        caption.ForeColor=muted; caption.Font=new Font("Segoe UI",9); caption.Dock=DockStyle.Fill; caption.AutoEllipsis=true;
        caption.TextAlign=ContentAlignment.MiddleLeft;
        var transport=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3};
        transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));
        transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,70));
        var play=MakeButton("▶",false); play.Dock=DockStyle.Fill; play.Margin=new Padding(0,1,3,1);
        var seek=new TrackBar {Dock=DockStyle.Fill,TickStyle=TickStyle.None,Minimum=0,Maximum=1,Enabled=false,Margin=new Padding(3,0,3,0)};
        var time=new Label {Text="0:00",ForeColor=muted,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight,Font=new Font("Segoe UI",9)};
        bool syncing=false;
        play.Enabled=false; play.Click+=(s,e)=>view.Toggle();
        seek.Scroll+=(s,e)=>{if(!syncing) view.Seek(seek.Value);};
        view.FrameChanged+=()=>{
            syncing=true;
            try {
                play.Enabled=view.HasPreview; play.Text=view.Playing?"Ⅱ":"▶";
                seek.Enabled=view.FrameCount>1; seek.Maximum=Math.Max(1,view.FrameCount-1); seek.Value=view.Frame;
                time.Text=view.TimeText;
            } finally {syncing=false;}
        };
        transport.Controls.Add(play,0,0); transport.Controls.Add(seek,1,0); transport.Controls.Add(time,2,0);
        grid.Controls.Add(transport,0,2); grid.Controls.Add(caption,0,3);
        card.Controls.Add(grid); return card;
    }
    void OpenResults()
    {
        try {Directory.CreateDirectory(output.Text); Process.Start("explorer.exe","\""+output.Text+"\"");}
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    void ShowActivity()
    {
        using(var d=new Form {Text="Activity",Size=new Size(640,360),StartPosition=FormStartPosition.CenterParent,BackColor=bg}) {
            log.Dock=DockStyle.Fill; d.Controls.Add(log); d.ShowDialog(this); d.Controls.Remove(log);
        }
    }
    void ShowSettings()
    {
        if(busy) {MessageBox.Show(this,"Wait for the current job to finish.","Settings"); return;}
        using(var d=new Form {Text="Settings",Size=new Size(530,445),StartPosition=FormStartPosition.CenterParent,
            BackColor=bg,ForeColor=ink,Font=Font,MinimizeBox=false,MaximizeBox=false}) {
            var g=Grid(8); g.Dock=DockStyle.Fill; g.Padding=new Padding(18);
            for(int i=0;i<7;i++) g.RowStyles.Add(new RowStyle(SizeType.Absolute,47));
            g.RowStyles.Add(new RowStyle(SizeType.Percent,100)); d.Controls.Add(g);
            var rt=new TextBox {Text=root.Text}; var ot=new TextBox {Text=output.Text}; StyleText(rt); StyleText(ot);
            var mt=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,BackColor=surface,ForeColor=ink};
            foreach(var item in model.Items) mt.Items.Add(item); mt.SelectedItem=model.Text;
            var th=new NumericUpDown {DecimalPlaces=2,Increment=0.05M,Minimum=0,Maximum=1,Value=threshold.Value};
            var it=new NumericUpDown {Minimum=0,Maximum=5,Value=iterations.Value};
            var fp=new NumericUpDown {Minimum=1,Maximum=120,Value=fps.Value};
            SettingsRow(g,0,"Checkpoint",mt,null);
            SettingsRow(g,1,"Threshold",th,null);
            SettingsRow(g,2,"Refinement passes",it,null);
            SettingsRow(g,3,"WebP frames / sec",fp,null);
            SettingsRow(g,4,"Results folder",ot,()=>PickFolder(ot));
            SettingsRow(g,5,"Runtime folder",rt,()=>PickFolder(rt));
            var save=MakeButton("Apply settings",true); save.Width=120; save.Anchor=AnchorStyles.Right;
            save.Click+=(s,e)=>{root.Text=rt.Text; output.Text=ot.Text; RefreshModels();
                if(mt.SelectedItem!=null && model.Items.Contains(mt.SelectedItem)) model.SelectedItem=mt.SelectedItem;
                threshold.Value=th.Value; iterations.Value=it.Value; fps.Value=fp.Value; d.Close();};
            g.Controls.Add(save,0,6); d.ShowDialog(this);
        }
    }
    void SettingsRow(TableLayoutPanel g,int row,string label,Control control,Action browse)
    {
        var line=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,Margin=new Padding(0,4,0,4)};
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,135)); line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,browse==null?0:72));
        line.Controls.Add(new Label {Text=label,ForeColor=ink,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
        control.Dock=DockStyle.Fill; line.Controls.Add(control,1,0);
        if(browse!=null) {var b=MakeButton("Browse",false); b.Click+=(s,e)=>browse(); line.Controls.Add(b,2,0);}
        g.Controls.Add(line,0,row);
    }

    const string PreviewScript = @"import sys, os
from PIL import Image
src, dst = sys.argv[1:3]
frames = []
def add(im):
    im = im.convert('RGB')
    im.thumbnail((560, 380), Image.Resampling.LANCZOS)
    frames.append(im.quantize(colors=128))
if src.lower().endswith(('.webp', '.gif')):
    im = Image.open(src)
    for i in range(min(getattr(im, 'n_frames', 1), 96)):
        im.seek(i)
        add(im)
    delay = max(40, int(im.info.get('duration', 125)))
else:
    import av
    with av.open(src) as container:
        stream = container.streams.video[0]
        rate = float(stream.average_rate or 25)
        step = max(1, round(rate / 8))
        for i, frame in enumerate(container.decode(stream)):
            if i >= rate * 12 or len(frames) >= 96:
                break
            if i % step == 0:
                add(frame.to_image())
    delay = max(40, int(1000 * step / rate))
if not frames:
    raise ValueError('No video frames found')
frames[0].save(dst, save_all=True, append_images=frames[1:],
               duration=delay, loop=0, disposal=2)
";
    void LoadPreview(string path,bool input)
    {
        int generation=input ? ++inputGeneration : ++outputGeneration;
        var view=input ? inputView : outputView;
        var caption=input ? inputName : outputName;
        view.ClearPreview();
        if(input) {if(inputStream!=null) {inputStream.Dispose(); inputStream=null;}}
        else {if(outputStream!=null) {outputStream.Dispose(); outputStream=null;}}
        view.Invalidate();
        if(!File.Exists(path)) return;
        string runtime=root.Text;
        Task.Run(()=>{
            string script=null, gif=null;
            try {
                Directory.CreateDirectory(data);
                string stem=Path.Combine(data,"preview-"+Guid.NewGuid().ToString("N"));
                script=stem+".py"; gif=stem+".gif";
                File.WriteAllText(script,PreviewScript,Encoding.UTF8);
                var info=new ProcessStartInfo(Path.Combine(runtime,"python_embeded","python.exe"),
                    "-s \""+script+"\" \""+path+"\" \""+gif+"\"") {
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true, RedirectStandardOutput=true
                };
                using(var process=new Process {StartInfo=info}) {
                    process.Start();
                    var err=process.StandardError.ReadToEndAsync();
                    var stdout=process.StandardOutput.ReadToEndAsync();
                    if(!process.WaitForExit(90000)) {process.Kill(); throw new Exception("Preview timed out.");}
                    if(process.ExitCode!=0) throw new Exception(err.Result);
                }
                byte[] bytes=File.ReadAllBytes(gif);
                BeginInvoke((Action)(()=>{
                    if(IsDisposed || generation!=(input?inputGeneration:outputGeneration)) return;
                    var stream=new MemoryStream(bytes);
                    var image=Image.FromStream(stream);
                    view.SetPreview(image);
                    if(input) inputStream=stream; else outputStream=stream;
                    caption.Text=Path.GetFileName(path)+"  •  Loop preview";
                }));
            } catch {
                try {BeginInvoke((Action)(()=>{if(generation==(input?inputGeneration:outputGeneration))
                    caption.Text=Path.GetFileName(path)+"  •  Preview unavailable";}));} catch {}
            } finally {
                if(script!=null) try {File.Delete(script);} catch {}
                if(gif!=null) try {File.Delete(gif);} catch {}
            }
        });
    }
    string ResultPath(Dictionary<string,object> item,string folder)
    {
        try {
            var outputs=item["outputs"] as Dictionary<string,object>;
            var node=outputs["8"] as Dictionary<string,object>;
            var images=node["images"] as object[];
            var image=images[0] as Dictionary<string,object>;
            string name=Path.GetFileName(Convert.ToString(image["filename"]));
            string sub=image.ContainsKey("subfolder") ? Convert.ToString(image["subfolder"]) : "";
            string path=Path.GetFullPath(Path.Combine(folder,sub,name));
            string prefix=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            return path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ? path : null;
        } catch {return null;}
    }

    bool PickFolder(TextBox box)
    {
        using(var d=new FolderBrowserDialog()) { if(Directory.Exists(box.Text)) d.SelectedPath=box.Text;
            if(d.ShowDialog(this)!=DialogResult.OK) return false; box.Text=d.SelectedPath; return true; }
    }
    void PickVideo()
    {
        using(var d=new OpenFileDialog()) { d.Filter="Video files|*.mp4;*.mov;*.mkv;*.avi;*.webm;*.m4v;*.mpg;*.mpeg|All files|*.*";
            if(d.ShowDialog(this)==DialogResult.OK) video.Text=d.FileName; }
    }
    void RefreshModels()
    {
        string previous=model.Text;
        model.Items.Clear();
        try {
            string dir=Path.Combine(root.Text, "ComfyUI", "models", "checkpoints");
            if(Directory.Exists(dir)) foreach(var f in Directory.GetFiles(dir,"*sam3*.safetensors").OrderByDescending(x=>x))
                model.Items.Add(Path.GetFileName(f));
            if(model.Items.Contains(previous)) model.SelectedItem=previous;
            else if(model.Items.Count>0) model.SelectedIndex=0;
        } catch { }
    }
    void LoadSettings()
    {
        try {
            string f=Path.Combine(data,"settings.json"); if(!File.Exists(f)) return;
            var d=json.Deserialize<Dictionary<string,string>>(File.ReadAllText(f));
            if(d.ContainsKey("root")) root.Text=ResolvePath(d["root"]);
            if(d.ContainsKey("output")) output.Text=ResolvePath(d["output"]);
        } catch { }
    }
    void SaveSettings(string r,string o)
    {
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data,"settings.json"),json.Serialize(new Dictionary<string,string>{{"root",StorePath(r)},{"output",StorePath(o)}}));
    }
    static string ResolvePath(string p) { return Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(AppFolder,p)); }
    static string StorePath(string p)
    {
        string full=Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar);
        string prefix=AppFolder.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        return full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ? full.Substring(prefix.Length) : full;
    }
    void Say(string message)
    {
        if(IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke((Action)(()=>{ if(!IsDisposed) { status.Text=message; log.AppendText(message+Environment.NewLine); } })); } catch { }
    }
    void StartJob()
    {
        if(busy) return;
        string r=root.Text.Trim(), v=video.Text.Trim(), o=output.Text.Trim(), m=model.Text, p=prompt.Text.Trim();
        if(!File.Exists(Path.Combine(r,"python_embeded","python.exe")) || !File.Exists(Path.Combine(r,"ComfyUI","main.py"))) { MessageBox.Show("Select the ComfyUI portable folder containing python_embeded and ComfyUI."); return; }
        if(!File.Exists(v) || !File.Exists(Path.Combine(r,"ComfyUI","models","checkpoints",m)) || m.Length==0 || p.Length==0 || o.Length==0) { MessageBox.Show("Choose a video, a SAM3 checkpoint, a subject prompt and a results folder."); return; }
        double t=(double)threshold.Value; int n=(int)iterations.Value; double f=(double)fps.Value;
        busy=true; stopping=false; run.Enabled=false; cancel.Enabled=true; progress.Visible=true; log.Clear();
        Task.Run(()=> {
            string staged=null;
            try {
                Directory.CreateDirectory(o); SaveSettings(r,o);
                EnsureBackend(r,o);
                if(stopping) throw new OperationCanceledException();
                string input=Path.Combine(data,"input");
                string name=Guid.NewGuid().ToString("N")+Path.GetExtension(v).ToLowerInvariant();
                staged=Path.Combine(input,name); File.Copy(v,staged);
                Say("Submitting segmentation…");
                var payload=new Dictionary<string,object>{{"prompt",Graph(name,p,m,t,n,f)}};
                var response=Post("/prompt",payload);
                if(!response.ContainsKey("prompt_id")) throw new Exception("Workflow rejected: "+json.Serialize(response));
                string id=Convert.ToString(response["prompt_id"]);
                Say("Processing video. This may take several minutes.");
                while(true) {
                    if(stopping) throw new OperationCanceledException();
                    Thread.Sleep(1500);
                    if(backend==null || backend.HasExited) throw new Exception("The processing service stopped. See backend.log in the app data folder.");
                    var history=Get("/history/"+id);
                    if(!history.ContainsKey(id)) continue;
                    var item=history[id] as Dictionary<string,object>;
                    if(item==null) continue;
                    if(item.ContainsKey("status")) {
                        var state=item["status"] as Dictionary<string,object>;
                        if(state!=null && state.ContainsKey("status_str") && Convert.ToString(state["status_str"])=="error")
                            throw new Exception("Processing failed: "+json.Serialize(state));
                    }
                    if(item.ContainsKey("outputs")) {
                        string result=ResultPath(item,o);
                        if(result!=null && File.Exists(result)) {
                            try { BeginInvoke((Action)(()=>LoadPreview(result,false))); } catch {}
                        }
                        Say("Finished. Results saved in "+o);
                        break;
                    }
                }
            } catch(OperationCanceledException) { StopBackend(); Say("Cancelled."); }
              catch(Exception ex) { StopBackend(); Say("Error: "+ex.Message); }
            finally {
                if(staged!=null) { try { File.Delete(staged); } catch { } }
                try { BeginInvoke((Action)(()=>{busy=false; run.Enabled=true; cancel.Enabled=false; progress.Visible=false;})); } catch { }
            }
        });
    }
    static Dictionary<string,object> Node(string type, params object[] pairs)
    {
        var inputs=new Dictionary<string,object>();
        for(int i=0;i<pairs.Length;i+=2) inputs[(string)pairs[i]]=pairs[i+1];
        return new Dictionary<string,object>{{"class_type",type},{"inputs",inputs}};
    }
    static object[] Link(string id,int slot=0) { return new object[]{id,slot}; }
    static Dictionary<string,object> Graph(string file,string text,string checkpoint,double threshold,int passes,double fps)
    {
        // Expanded from the user's Video Segment (SAM3) subgraph and its composite.
        return new Dictionary<string,object> {
            {"1",Node("LoadVideo","file",file)},
            {"2",Node("GetVideoComponents","video",Link("1"))},
            {"3",Node("CheckpointLoaderSimple","ckpt_name",checkpoint)},
            {"4",Node("CLIPTextEncode","clip",Link("3",1),"text",text)},
            {"5",Node("SAM3_Detect","model",Link("3"),"image",Link("2"),"conditioning",Link("4"),"threshold",threshold,"refine_iterations",passes,"individual_masks",false)},
            {"6",Node("InvertMask","mask",Link("5"))},
            {"7",Node("PorterDuffImageComposite","source",Link("2"),"source_alpha",Link("6"),"destination",Link("2"),"destination_alpha",Link("6"),"mode","SRC")},
            {"8",Node("SaveAnimatedWEBP","images",Link("7"),"filename_prefix","Segmented","fps",fps,"lossless",true,"quality",80,"method","default")},
            {"9",Node("MaskToImage","mask",Link("5"))},
            {"10",Node("SaveAnimatedWEBP","images",Link("9"),"filename_prefix","Mask","fps",fps,"lossless",true,"quality",80,"method","default")}
        };
    }
    void EnsureBackend(string r,string o)
    {
        if(backend!=null && !backend.HasExited && activeOutput==o && activeRoot==r) return;
        StopBackend();
        Directory.CreateDirectory(data);
        foreach(string sub in new[]{"input","temp","user"}) Directory.CreateDirectory(Path.Combine(data,sub));
        var listener=new TcpListener(IPAddress.Loopback,0); listener.Start(); port=((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        string args="-s ComfyUI\\main.py --windows-standalone-build --disable-auto-launch --disable-all-custom-nodes --database-url sqlite:///:memory: --listen 127.0.0.1 --port "+port+
            " --input-directory \""+Path.Combine(data,"input")+"\" --temp-directory \""+Path.Combine(data,"temp")+
            "\" --user-directory \""+Path.Combine(data,"user")+"\" --output-directory \""+o+"\"";
        var info=new ProcessStartInfo(Path.Combine(r,"python_embeded","python.exe"),args) {
            WorkingDirectory=r, UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true
        };
        backend=new Process {StartInfo=info, EnableRaisingEvents=true};
        object sync=new object(); string logfile=Path.Combine(data,"backend.log");
        Action<string> append = line=>{ if(line==null) return; try { lock(sync) File.AppendAllText(logfile,line+Environment.NewLine); } catch { } };
        backend.OutputDataReceived+=(s,e)=>append(e.Data); backend.ErrorDataReceived+=(s,e)=>append(e.Data);
        backend.Start(); backend.BeginOutputReadLine(); backend.BeginErrorReadLine(); activeOutput=o; activeRoot=r;
        Say("Starting the local SAM3 runtime…");
        var timer=Stopwatch.StartNew();
        while(timer.Elapsed.TotalMinutes<5) {
            if(stopping) throw new OperationCanceledException();
            if(backend.HasExited) throw new Exception("Runtime failed to start. See "+logfile);
            try { Get("/system_stats"); Say("Runtime ready."); return; } catch { Thread.Sleep(1000); }
        }
        throw new Exception("Runtime startup timed out. See "+logfile);
    }
    void StopBackend()
    {
        var p=backend; backend=null; activeOutput=null; activeRoot=null;
        if(p!=null) { try { if(!p.HasExited) p.Kill(); } catch { } }
    }
    Dictionary<string,object> Get(string path) { return Request(path,null); }
    Dictionary<string,object> Post(string path,object body) { return Request(path,body); }
    Dictionary<string,object> Request(string path,object body)
    {
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+port+path);
        req.Proxy=null; req.Timeout=10000;
        if(body!=null) {
            req.Method="POST"; req.ContentType="application/json";
            byte[] bytes=Encoding.UTF8.GetBytes(json.Serialize(body)); req.ContentLength=bytes.Length;
            using(var stream=req.GetRequestStream()) stream.Write(bytes,0,bytes.Length);
        }
        try { using(var res=req.GetResponse()) using(var reader=new StreamReader(res.GetResponseStream()))
            return json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd()); }
        catch(WebException ex) {
            if(ex.Response!=null) using(var reader=new StreamReader(ex.Response.GetResponseStream()))
                throw new Exception(reader.ReadToEnd());
            throw;
        }
    }
}

class PreviewView : Control
{
    Image preview;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    System.Drawing.Imaging.FrameDimension dimension;
    int frames, frame, delay=125;
    public event Action FrameChanged;
    public bool HasPreview {get {return preview!=null;}}
    public bool Playing {get {return timer.Enabled;}}
    public int FrameCount {get {return frames;}}
    public int Frame {get {return frame;}}
    public string TimeText {get {
        int seconds=frame*delay/1000;
        return (seconds/60)+":"+(seconds%60).ToString("00");
    }}
    public PreviewView()
    {
        DoubleBuffered=true;
        timer.Interval=125;
        timer.Tick+=(s,e)=>{if(frames>1) Seek((frame+1)%frames);};
    }
    void Notify() {Invalidate(); var handler=FrameChanged; if(handler!=null) handler();}
    public void ClearPreview()
    {
        timer.Stop(); if(preview!=null) {preview.Dispose(); preview=null;}
        frames=0; frame=0; Notify();
    }
    public void SetPreview(Image image)
    {
        ClearPreview(); preview=image;
        dimension=new System.Drawing.Imaging.FrameDimension(image.FrameDimensionsList[0]);
        frames=image.GetFrameCount(dimension); frame=0; delay=125;
        try {
            byte[] value=image.GetPropertyItem(0x5100).Value;
            if(value.Length>=4) delay=Math.Max(40,Math.Min(1000,BitConverter.ToInt32(value,0)*10));
        } catch(ArgumentException) {}
        timer.Interval=delay; if(frames>1) timer.Start(); Notify();
    }
    public void Toggle()
    {
        if(frames<2) return;
        if(timer.Enabled) timer.Stop(); else timer.Start(); Notify();
    }
    public void Seek(int index)
    {
        if(preview==null || frames==0) return;
        frame=Math.Max(0,Math.Min(frames-1,index));
        preview.SelectActiveFrame(dimension,frame); Notify();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(preview==null || Width<1 || Height<1) return;
        float scale=Math.Min((float)Width/preview.Width,(float)Height/preview.Height);
        int w=(int)(preview.Width*scale), h=(int)(preview.Height*scale);
        e.Graphics.DrawImage(preview,new Rectangle((Width-w)/2,(Height-h)/2,w,h));
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) {timer.Dispose(); if(preview!=null) {preview.Dispose(); preview=null;}}
        base.Dispose(disposing);
    }
}

class Card : Panel
{
    readonly Color border;
    public Card(Color background,Color borderColor)
    {
        BackColor=background; border=borderColor;
        DoubleBuffered=true; Resize+= (s,e)=>RoundRegion();
    }
    System.Drawing.Drawing2D.GraphicsPath Shape(Rectangle r)
    {
        int d=16;
        var p=new System.Drawing.Drawing2D.GraphicsPath();
        if(r.Width<d || r.Height<d) {p.AddRectangle(r); return p;}
        p.AddArc(r.Left,r.Top,d,d,180,90);
        p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        p.CloseFigure(); return p;
    }
    void RoundRegion()
    {
        if(Width<1 || Height<1) return;
        using(var p=Shape(ClientRectangle)) {var old=Region; Region=new Region(p); if(old!=null) old.Dispose();}
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(Width<2 || Height<2) return;
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var p=Shape(new Rectangle(0,0,Width-1,Height-1)))
        using(var pen=new Pen(border)) e.Graphics.DrawPath(pen,p);
    }
}
