using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed partial class Desk:Form {
    const int W=1110,H=644, X=100,Y=207, CW=90,RH=43;
    static Color C(int v){return Color.FromArgb(255,(v>>16)&255,(v>>8)&255,v&255);}
    static readonly Color bg=C(0x10141b),panel=C(0x181f29),stroke=C(0x2c3745),ink=C(0xf1f6fb),
        grey=C(0x93a6ba),mint=C(0x55e0c3),dim=C(0x263341),warn=C(0xffbf68),cyan=C(0x91caff);
    static readonly string[] labels={"L","R","C","LFE","BL","BR","SL","SR"};
    Patch p=new Patch();
    readonly Patch[] slots=new Patch[8];
    int selected=-1,hover=-1,offsetX,offsetY;
    bool live=false;
    string note="";
    int expires=0;
    float zoom;
    Graphics g;
    readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    readonly Timer timer=new Timer{Interval=350};
    readonly ToolTip tip=new ToolTip{InitialDelay=400,AutoPopDelay=12000};
    string[] bus=Patch.buses;
    readonly Session local;
    string lastSnapshot="",lastWarning="";
    long fileVersion=-1;
    bool coreRunning;
    public Desk(bool test,string login=null){
        Text="Matrix8x8 Plus    /    Voicemeeter Potato";
        AutoScaleMode=AutoScaleMode.None;BackColor=bg;DoubleBuffered=true;
        StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(802,556);
        var a=Screen.PrimaryScreen.WorkingArea;
        using(var ctx=CreateGraphics())zoom=test?1:Math.Min(ctx.DpiX/96,Math.Min((a.Width-40f)/W,(a.Height-80f)/H));
        ClientSize=new Size((int)(W*zoom),(int)(H*zoom));
        Icon=GridIcon();
        if(test)local=new Session();
        else Request("start","--offline");
        Sync(false);
        if(!test&&auto.detection!="nonzero"){
            if(login!=null)throw new InvalidOperationException("已有旧版核心在运行。");
            bool reconnect=live;
            if(MessageBox.Show("当前后台仍在使用旧版活动门限。切换到新版非零检测需要重启 MatrixCore，音频会短暂中断。现在切换吗？选择“否”会保留原后台并退出新版窗口。",
                "切换检测方式",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes){
                Shown+=(s,e)=>Close();return;
            }
            Request("stop");
            if(reconnect)Request("start");else Request("start","--offline");
            Sync(false);
        }
        if(!test){
            if(login!=null){Request("start","--login");Sync(false);}
            InitTray(login=="tray");
        }
        timer.Tick+=Tick;timer.Start();
        Resize+=(s,e)=>Invalidate();
        MouseLeave+=(s,e)=>{hover=-1;Invalidate();};
        FormClosing+=(s,e)=>{if(!e.Cancel)timer.Stop();};
        FormClosed+=(s,e)=>{foreach(var f in fonts.Values)f.Dispose();timer.Dispose();tip.Dispose();};
    }
    void Note(string s){note=s;expires=Environment.TickCount+5500;Invalidate();}
    static string Validate(string raw){
        var result=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(raw) as Dictionary<string,object>;
        if(!(bool)result["ok"])throw new InvalidOperationException((string)result["error"]);
        return raw;
    }
    string Request(params string[] args){
        return Validate(local==null?Cli.Send(args):local.HandleCommand(args,true));
    }
    void Sync(bool poll){
        string raw;
        if(local!=null||!poll)raw=Request("snapshot");
        else{
            raw=Cli.Send(new[]{"snapshot"},true);
            if(raw==null)return;
            if(raw==""){
                long stamp=0;
                for(int i=-1;i<8;i++)stamp=unchecked(stamp*31+File.GetLastWriteTimeUtc(Patch.Slot(i)).Ticks);
                if(!coreRunning&&stamp==fileVersion)return;
                fileVersion=stamp;
                raw=Request("snapshot");
            }
        }
        if(raw==lastSnapshot)return;
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        var res=(Dictionary<string,object>)json.DeserializeObject(Validate(raw));
        var data=(Dictionary<string,object>)res["data"];
        if(!res.ContainsKey("autoMix"))throw new InvalidOperationException("请先退出旧版窗口，用 MatrixCLI.exe stop 停止旧版核心，再启动新版。");
        auto=json.ConvertToType<AutoInfo>(res["autoMix"]);live=(bool)res["connected"];coreRunning=(bool)res["running"];
        waitingForAudio=res.ContainsKey("waitingForAudio")&&(bool)res["waitingForAudio"];
        p.page=Array.IndexOf(bus,(string)res["tab"]);
        p.g=json.ConvertToType<float[]>(data["g"]);
        var names=json.ConvertToType<string[]>(data["names"]);
        for(int i=0;i<8;i++)slots[i]=names[i]==null?null:new Patch{name=names[i]};
        selected=res["preset"]==null?-1:(int)res["preset"]-1;
        string warning=(string)res["warning"];
        if(warning!=""&&warning!=lastWarning)Note(warning);
        lastWarning=warning;lastSnapshot=raw;Invalidate();
#if CLI_TEST
        File.WriteAllText(Path.Combine(Patch.Dir,"gui-state.json"),raw);
#endif
    }
    void Apply(params string[] args){
        if(!coreRunning&&local==null)Request("start","--offline");
        Request(args);Sync(false);
    }
    void Tick(object sender,EventArgs e){
        if(note!=""&&Environment.TickCount-expires>=0){note="";Invalidate();}
#if CLI_TEST
        if(File.Exists(Path.Combine(Patch.Dir,"close-view"))){ExitView(false);return;}
#endif
        if(Enabled||autoWindow!=null)Safe(()=>{
            Sync(true);
            RefreshTray();
            if(autoWindow!=null)autoWindow.UpdateStatus(this);
        });
    }
    void ToggleAudio(){
        Apply(live||waitingForAudio?"disconnect":"connect");
        Note(live?"已接通。关闭窗口后可从托盘重新打开。":"已断开，核心仍可接收命令。");
    }
    void Store(int i,string name=null){
        if(name==null)Apply("save",(i+1).ToString());else Apply("save",(i+1).ToString(),name);
        Note("已快存 "+(i+1)+"  ·  "+slots[i].name+"    右键名称可重命名");
    }
    void Recall(int i){
        if(slots[i]==null){Note("这是空位。点右侧保存图标，存入当前全部路由。");return;}
        bool wasAuto=auto.settings.enabled;
        Apply("load",(i+1).ToString());
        Note("已调用 "+slots[i].name+(wasAuto&&!auto.settings.enabled?"    手动接管，自动上混已关闭":"    可用撤销按钮返回"));
    }
    void Rename(int i){
        if(slots[i]==null)return;
        string s=Ask("预设名称",slots[i].name,24);
        if(!String.IsNullOrWhiteSpace(s))Apply("rename",(i+1).ToString(),s.Trim());
    }
    void Files(bool save){
        using(FileDialog f=save?(FileDialog)new SaveFileDialog():new OpenFileDialog()){
            Directory.CreateDirectory(Patch.Dir);f.InitialDirectory=Patch.Dir;f.Filter="矩阵配置 (*.xml)|*.xml";
            f.DefaultExt="xml";f.RestoreDirectory=true;
            if(save)f.FileName="Matrix-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".xml";
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            Apply(save?"export":"import",f.FileName);
            Note(save?"已导出全部路由。":"已载入 "+Path.GetFileName(f.FileName));
        }
    }
    string Ask(string label,string value,int max){return Ask(this,label,value,max);}
    static string Ask(Form owner,string label,string value,int max){
        using(var f=new Form{Text=label,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
            StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(308,103),BackColor=panel,ShowInTaskbar=false}){
            var t=new TextBox{Text=value,MaxLength=max,Font=new Font("Microsoft YaHei UI",12),Bounds=new Rectangle(14,13,280,30)};
            var ok=new Button{Text="确定",DialogResult=DialogResult.OK,Bounds=new Rectangle(209,57,85,32),BackColor=mint,FlatStyle=FlatStyle.Flat};
            var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(115,57,85,32),BackColor=stroke,ForeColor=ink,FlatStyle=FlatStyle.Flat};
            f.Controls.AddRange(new Control[]{t,ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;
            f.Shown+=(s,e)=>t.SelectAll();
            return f.ShowDialog(owner)==DialogResult.OK?t.Text:null;
        }
    }
    void Set(int r,int c,float v){
        int ix=p.Index(r,c);v=Math.Min(1,Math.Max(v,0));if(p.g[ix]==v)return;
        Apply("set",bus[p.page],(c+1).ToString(),(r+1).ToString(),(v*100).ToString("0.######",System.Globalization.CultureInfo.InvariantCulture));
    }
    // Hit IDs are shared by painting, mouse input and offline UI tests.
    int Hit(int x,int y){
        if(y>=18&&y<57&&x>=501&&x<746)return x>=710?9:8;
        if(auto.settings.enabled&&y>=569&&y<604&&x>=350&&x<820)return 8;
        if(y>=18&&y<57&&x>=954&&x<1086)return 1;
        if(x>=24&&x<824&&y>=88&&y<137)return 10+(x-24)/100;
        if(x>=X&&x<X+8*CW&&y>=Y&&y<Y+8*RH)return 100+(y-Y)/RH*8+(x-X)/CW;
        if(x>=862&&x<1076&&y>=134&&y<134+8*47)return 200+(y-134)/47+(x>=1031?10:0);
        if(y>=520&&y<558&&x>=862&&x<1076)return x<970?5:6;
        if(y>=90&&y<124&&x>=1025&&x<=1080)return 7;
        if(y>=569&&y<606&&x>=24&&x<342)return 40+(x-24)/106;
        return -1;
    }
    void Act(int id,bool right){
        if(id==1)ToggleAudio();
        else if(id==8)ToggleAuto();
        else if(id==9)EditAuto();
        else if(id==5||id==6)Files(id==6);
        else if(id==7){Directory.CreateDirectory(Patch.Dir);Process.Start("explorer.exe","\""+Patch.Dir+"\"");}
        else if(id>=10&&id<18){Apply("tab",bus[id-10]);note="";}
        else if(id==40){Apply("undo");Note("已撤销上一步。");}
        else if(id==41){Apply("clear",bus[p.page]);Note("本页所有输出已静音。");}
        else if(id==42){Apply("reset",bus[p.page]);Note("本页已恢复一对一直通。");}
        else if(id>=100&&id<164){
            int r=(id-100)/8,c=(id-100)%8;float v=p.g[p.Index(r,c)];
            if(right){
                string s=Ask(bus[p.page]+" IN "+(c+1)+" → "+bus[p.page]+" OUT "+(r+1)+"    增益 0–100 %",(v*100).ToString("0.##"),8);
                if(s==null)return;
                float x;if(!float.TryParse(s,out x)||!(x>=0&&x<=100)){Note("请输入 0 到 100 的百分比。");return;} Set(r,c,x/100);
            }else Set(r,c,v>0?0:1);
        }
        else if(id>=200&&id<208){if(right)Rename(id-200);else Recall(id-200);}
        else if(id>=210&&id<218)Store(id-210);
        Invalidate();
    }
    void Safe(Action a){try{a();}catch(Exception e){Note("操作失败，"+e.Message);}}
    int HitAt(MouseEventArgs e){return Hit((int)((e.X-offsetX)/zoom),(int)((e.Y-offsetY)/zoom));}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);int i=HitAt(e);
        if(e.Button==MouseButtons.Left||(e.Button==MouseButtons.Right&&((i>=100&&i<164)||(i>=200&&i<208))))Safe(()=>Act(i,e.Button==MouseButtons.Right));
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);int i=HitAt(e)-100;
        if(i>=0&&i<64)Safe(()=>Set(i/8,i%8,p.g[p.Index(i/8,i%8)]+Math.Sign(e.Delta)*.05f));
    }
    protected override void OnMouseMove(MouseEventArgs e){
        int i=HitAt(e);if(i==hover)return;hover=i;Cursor=i<0?Cursors.Default:Cursors.Hand;
        string msg="";
        if(i>=10&&i<18)msg="打开 BUS "+bus[i-10]+"，其他页面继续工作";
        if(i>=200&&i<208)msg=auto.settings.enabled?"手动调用会关闭自动上混，右键重命名":"单击直接调用，右键重命名";
        if(i>=210&&i<218)msg="保存所有总线并覆盖此槽，旧版本保留为 .bak";
        if(i==8)msg=auto.settings.enabled?"关闭自动上混":"按上次配置开启自动上混";
        if(i==9)msg="打开自动上混配置";
        if(i==41)msg="清空本页的所有连线，其他页不变";
        if(i==42)msg="本页恢复原始一对一映射";
        tip.SetToolTip(this,msg);Invalidate();
    }
    void Box(int x,int y,int w,int h,Color col,int radius=6){
        using(var fill=new SolidBrush(col)){
            if(radius==0){g.FillRectangle(fill,x,y,w,h);return;}
            using(var path=new GraphicsPath()){
                int d=radius*2;path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
                path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
                path.CloseFigure();g.FillPath(fill,path);
            }
        }
    }
    void Line(int x1,int y1,int x2,int y2,Color col,float size=1){
        using(var pen=new Pen(col,size))g.DrawLine(pen,x1,y1,x2,y2);
    }
    void TextAt(string s,int x,int y,int w,int h,int px,Color col,bool bold=false,bool center=false){
        int k=px+(bold?100:0);Font f;
        if(!fonts.TryGetValue(k,out f))fonts[k]=f=new Font("Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        using(var sf=new StringFormat{Alignment=center?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center,
            FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
        using(var b=new SolidBrush(col))g.DrawString(s,f,b,new RectangleF(x,y,w,h),sf);
    }
    void Btn(int id,string label,int x,int y,int w,int h){
        Box(x,y,w,h,hover==id?C(0x35475b):dim);TextAt(label,x,y,w,h,14,ink,false,true);
    }
    protected override void OnPaint(PaintEventArgs e){
        g=e.Graphics;g.Clear(bg);
        zoom=Math.Min((float)ClientSize.Width/W,(float)ClientSize.Height/H);
        offsetX=(int)((ClientSize.Width-W*zoom)/2);offsetY=(int)((ClientSize.Height-H*zoom)/2);g.TranslateTransform(offsetX,offsetY);g.ScaleTransform(zoom,zoom);g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        for(int j=0;j<3;j++)for(int i=0;i<3;i++)Box(26+i*11,24+j*11,8,8,(i+j==2||i*j==0&&i+j==1)?mint:dim,2);
        TextAt("Matrix8x8",69,16,162,42,25,ink,true);
        Box(224,25,65,24,C(0x213e3a));TextAt("PLUS",224,25,65,24,12,mint,true,true);
        TextAt("Voicemeeter Potato",312,19,224,37,14,grey);
        AutoHeader();
        Box(762,33,9,9,live?mint:warn,4);
        TextAt(live?"后台已连接  ·  8 页运行":waitingForAudio?"等待 Voicemeeter":coreRunning?"核心运行  ·  未接通音频":"核心已停止",780,18,172,38,14,live?mint:warn);
        Box(954,18,132,38,live?dim:(hover==1?C(0x86f7de):mint),8);
        TextAt(live?"断开连接":waitingForAudio?"取消等待":"连接音频",954,18,132,38,15,live?ink:bg,true,true);
        Line(24,74,1086,74,stroke);
        for(int i=0;i<8;i++){
            int x=24+i*100;bool active=p.page==i;
            Box(x,88,96,45,active?mint:hover==10+i?C(0x34455a):dim,7);
            Box(x,122,96,12,active?mint:hover==10+i?C(0x34455a):dim,0);
            TextAt("BUS "+bus[i],x,88,96,45,17,active?bg:ink,true,true);
        }
        Line(24,134,820,134,mint,2);
        TextAt("通道",24,148,72,29,14,grey,true);
        TextAt("增益 %",24,175,76,21,12,grey);
        bool risk=false;
        for(int i=0;i<8;i++){
            int x=X+i*CW,y=Y+i*RH;
            TextAt("IN "+(i+1),x,151,84,22,14,ink,true,true);
            TextAt(labels[i],x,174,84,20,12,grey,false,true);
            bool high=p.PeakSum(i)>1.00001;risk|=high;
            TextAt("OUT "+(i+1),24,y,66,36,14,high?warn:ink,true);
            if(high)Box(86,y+14,5,7,warn,2);
        }
        for(int i=0;i<64;i++){
            int r=i/8,c=i%8,x=X+c*CW,y=Y+r*RH;
            float v=p.g[p.Index(r,c)];bool h=hover==100+i;
            bool lit=hover>=100&&hover<164&&((hover-100)%8==c||(hover-100)/8==r);
            bool lowpass=p.page==2&&FilterRoute&&r==3&&c<2;
            bool missing=p.page==2&&Blocked&&r==3&&c==3;
            Color fill=missing?C(0x443222):lowpass?C(0x203954):v>0?C(0x19423e):lit?dim:panel;
            if(h)Box(x,y,84,36,ink);
            Box(x+1,y+1,82,34,fill,5);
            if(v>0)Box(x+6,y+32,Math.Max(1,(int)(72*v)),2,mint,0);
            if(lowpass){
                TextAt("自动低通",x,y,84,19,13,cyan,true,true);
                TextAt("直通 "+(v*100).ToString("0.##")+"%",x,y+17,84,15,11,v>0?warn:grey,false,true);
            }else if(missing)TextAt("补偿关闭",x,y,84,35,13,warn,true,true);
            else TextAt(v==0?"–":(v*100).ToString("0.##")+"%",x,y,84,35,15,v>0?(mint):h?ink:C(0x526277),v>0,true);
        }
        Btn(40,"撤销",24,569,98,35);Btn(41,"清空本页",130,569,98,35);Btn(42,"重置本页",236,569,98,35);
        if(auto.settings.enabled)DrawAutoStatus();
        else TextAt("单击格子开关  ·  右键输入百分比  ·  滚轮微调 5%",360,569,463,35,14,grey,false,true);
        Box(849,87,237,518,panel,12);
        TextAt("快速预设",864,92,144,30,17,ink,true);
        TextAt("目录",1024,92,53,30,13,hover==7?ink:cyan,false,true);
        for(int i=0;i<8;i++){
            int y=134+i*47;bool a=selected==i;
            Box(862,y,166,40,a?C(0x1e4843):hover==200+i?C(0x34455a):dim,7);
            TextAt((i+1).ToString("00"),867,y,34,40,13,a?mint:grey,true,true);
            TextAt(slots[i]==null?"空位":slots[i].name,904,y,122,40,14,slots[i]==null?grey:a?mint:ink,true);
            Box(1032,y,42,40,hover==210+i?C(0x396060):dim,7);
            Color q=hover==210+i?mint:grey;
            Box(1045,y+12,16,16,q,2);Box(1048,y+12,9,6,dim,0);Box(1048,y+21,10,6,dim,1);
            Line(1055,y+13,1055,y+16,q);
        }
        Btn(5,"导入 XML",862,520,101,38);Btn(6,"导出 XML",973,520,101,38);
        TextAt("点击调用  ·  右键命名  ·  右侧快存",850,564,235,35,12,grey,false,true);
        string hint=risk?"橙色行的增益总和超过 100%，混音可能削波。":"每个标签页独立路由，切页不影响声音。一个预设保存全部八页。";
        if(DirectBass)hint="A3 左右声道有全频直通 OUT 4，可能叠加削波。只要低通补偿时，请清零 IN 1、2 → OUT 4。";
        if(Blocked)hint="补偿未生效。请开启 A3 的 IN 4 → OUT 4。"+(DirectBass?"当前左右声道仍全频直通 OUT 4，建议清零这两格。":"");
        if(hover>=100&&hover<164){
            int r=(hover-100)/8,c=(hover-100)%8;
            hint=bus[p.page]+"  IN "+(c+1)+"   →   "+bus[p.page]+"  OUT "+(r+1)+"      当前增益 "+(p.g[p.Index(r,c)]*100).ToString("0.##")+"%      该输出所有来源合计 "+(100*p.PeakSum(r)).ToString("0.##")+"%";
            if(p.page==2&&r==3&&c<2&&FilterRoute)hint="蓝色表示自动低通补偿。单击只改变全频直通增益，保留 0% 即可只送低频。";
            if(p.page==2&&r==3&&c==3&&Blocked)hint="IN 4 → OUT 4 当前为 0%。单击恢复至 100%，同时接通原生 LFE 和自动低音补偿。";
        }
        TextAt(note!=""?note:hint,24,609,1060,28,13,note!=""?cyan:risk?warn:grey);
    }
    static void Check(bool valid,string msg){if(!valid)throw new Exception(msg);}
    static void Tests(){
        Patch.Dir=Path.Combine(Environment.CurrentDirectory,"obj","tests-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Patch.Dir);
        if(!Environment.GetCommandLineArgs().Contains("--installed-xml")){
            Patch.Legacy=Path.Combine(Patch.Dir,"legacy.xml");
            var rows=Enumerable.Range(0,8).Select(r=>"<Matrix8x8 nOut='"+(r+1)+"' "+String.Join(" ",Enumerable.Range(0,8).Select(c=>"g"+(c+1)+"='"+(c==new[]{4,5,2,3,6,7,-1,-1}[r]?1:0)+"'"))+" />");
            File.WriteAllText(Patch.Legacy,"<VBAudioVoicemeeterMatrix8x8><Matrix8x8Configuration nBus='2'/>"+String.Join("",rows)+"</Matrix8x8Configuration></VBAudioVoicemeeterMatrix8x8>");
        }
        var original=File.ReadAllBytes(Patch.Legacy);
        using(var form=new Desk(true)){
            var p=form.p; if(form.note!="")throw new Exception(form.note+Patch.Legacy);
            Check(p.Same(form.local.slots[0])&&p.page==2&&p.g[p.Index(0,4)]==1&&p.g[p.Index(1,5)]==1,"Original import");
            var expected=p.Copy();
            for(int b=0;b<8;b++){
                form.Act(form.Hit(74+b*100,110),false);
                Check(form.p.page==b && form.p.g.Zip(expected.g,(aa,bb)=>Math.Abs(aa-bb)<0.000001f).All(x=>x),"No side effects when changing tabs");
                form.Set(3,0,(b+1)*.07f);expected.g[Patch.Id(b,3,0)]=(b+1)*.07f;
                Check(form.p.g.Zip(expected.g,(aa,bb)=>Math.Abs(aa-bb)<0.000001f).All(x=>x),"Tab isolation");
            }
            form.Act(form.Hit(74,110),false);form.Act(form.Hit(200,221),false);
            Check(form.p.g[1]==1&&form.p.g[Patch.Id(2,0,4)]==1,"Fan-out");
            form.Act(form.Hit(1040,205),false);
            var q=form.p.Copy();
            form.Act(form.Hit(925,149),false);Check(form.p.Same(form.local.slots[0]),"Recall slot 1");
            form.Act(form.Hit(925,200),false);Check(form.p.Same(q),"Recall slot 2");
            form.Act(42,false);Check(form.p.g[1]==0&&form.p.g[Patch.Id(2,0,4)]==1,"Reset one tab");
            form.Act(40,false);Check(form.p.Same(q),"Undo");
            form.Store(1,"八页测试");Check(File.Exists(Patch.Slot(1)+".bak"),"Backup");
            Check(Patch.Read(Patch.Slot(-1)).Same(q),"Reload");
            form.Recall(0);form.note="";form.slots[1]=null;
            using(var bmp=new Bitmap(W,H))using(var surface=Graphics.FromImage(bmp)){form.OnPaint(new PaintEventArgs(surface,new Rectangle(0,0,W,H)));bmp.Save("obj/preview.png");}
            Check(form.Hit(709,35)==8&&form.Hit(710,35)==9&&form.Hit(730,35)==9,"Auto split hit targets");
            form.Act(form.Hit(540,35),false);
            Check(form.auto.settings.enabled,"Direct enable");
            form.Act(form.Hit(650,35),false);
            Check(!form.auto.settings.enabled,"Direct disable");
            form.Act(8,false);
            form.Act(200,false);
            Check(!form.auto.settings.enabled,"GUI manual recall exits auto");
            form.auto.settings.enabled=true;form.auto.state="stereo";form.auto.route="upmix";form.auto.activeMask=3;
            form.live=true;form.p.page=2;form.note="";form.slots[1]=null;
            int gate=Patch.Id(2,3,3);form.p.g[gate]=0;
            Check(!form.FilterRoute&&form.AutoSummary().Contains("0%"),"Muted supplement feedback");
            form.p.g[gate]=1;
            Check(form.FilterRoute&&form.AutoSummary().Contains("120 Hz"),"Active supplement feedback");
            using(var bmp=new Bitmap(W,H))using(var surface=Graphics.FromImage(bmp)){form.OnPaint(new PaintEventArgs(surface,new Rectangle(0,0,W,H)));bmp.Save("obj/active.png");}
            using(var dialog=new AutoDialog(form.auto,Array.ConvertAll(form.slots,x=>x==null?null:x.name))){
                dialog.Opacity=0;dialog.ShowInTaskbar=false;dialog.Show();Application.DoEvents();
                dialog.UpdateStatus(form);dialog.TestHelp();
                using(var pic=new Bitmap(dialog.Width,dialog.Height)){
                    dialog.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));pic.Save("obj/automix.png");
                }
                dialog.Close();
            }
            Audio.SetPatch(form.p.g);
            Check(Audio.State()==0,"Offline");
        }
        Check(File.ReadAllBytes(Patch.Legacy).SequenceEqual(original),"Original unchanged");
        File.WriteAllText("obj/test.log","OK: import, all 8 BUS tabs, independent routing, mouse-only recall, undo, save, backup, reload, original unchanged, offline DLL.");
    }
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread] static int Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length>0&&args[0]=="--test"){
            try{Tests();return 0;}catch(Exception e){File.WriteAllText("obj/test.log",e.ToString());return 1;}
        }
        string login=args.Length==2&&args[0]=="--login"&&(args[1]=="tray"||args[1]=="window")?args[1]:null;
        if(args.Length>0&&login==null)return Cli.Main(args);
        bool first;
        using(var mutex=new System.Threading.Mutex(true,Cli.Gate+".View",out first)){
            if(!first){
                if(login==null){
                    try{using(var open=System.Threading.EventWaitHandle.OpenExisting(Cli.Gate+".Show"))open.Set();}
                    catch(System.Threading.WaitHandleCannotBeOpenedException){MessageBox.Show("请先关闭旧版 Matrix8x8 Plus 窗口。");}
                }
                return 0;
            }
            try{using(var desk=new Desk(false,login)){
#if CLI_TEST
                desk.ShowInTaskbar=false;desk.Opacity=0;
#endif
                Application.Run(desk);
            }}catch(Exception ex){if(login!="tray")MessageBox.Show(ex.Message,"Matrix8x8 Plus");return 1;}
        }
        return 0;
    }
}
