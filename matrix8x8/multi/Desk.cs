using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed class Desk:Form {
    const int W=1110,H=710, X=100,Y=279, CW=90,RH=42;
    static Color C(int v){return Color.FromArgb(255,(v>>16)&255,(v>>8)&255,v&255);}
    static readonly Color bg=C(0x10141b),panel=C(0x181f29),stroke=C(0x2c3745),ink=C(0xf1f6fb),
        grey=C(0x93a6ba),mint=C(0x55e0c3),dim=C(0x263341),warn=C(0xffbf68),cyan=C(0x91caff);
    static readonly string[] labels={"L","R","C","LFE","BL","BR","SL","SR"};
    Patch p=new Patch();
    readonly Patch[] slots=new Patch[8];
    readonly Stack<Patch> undo=new Stack<Patch>();
    int selected=-1,hover=-1,previous,stall,saveAt=0,offsetX,offsetY;
    bool live=false;
    string note="";
    int expires=0;
    float zoom;
    Graphics g;
    readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    readonly Timer timer=new Timer{Interval=160};
    readonly ToolTip tip=new ToolTip{InitialDelay=400,AutoPopDelay=12000};
    string[] bus=Patch.buses;
    readonly string[] errors={"","找不到 VoicemeeterRemote64.dll。","请先启动 Voicemeeter Potato。","此版本仅支持 Voicemeeter Potato。",
        "输出插件接口正被占用。请退出原版 Matrix 8 或其他占用 OUT 的插件，再点连接。","音频流启动失败，请检查音频引擎。","音频引擎已变更，请重新连接。","声道数量异常，已断开。"};
    public Desk(bool test){
        Text="Matrix 8×8 Multi    /    Voicemeeter Potato";
        AutoScaleMode=AutoScaleMode.None;BackColor=bg;DoubleBuffered=true;
        StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(802,556);
        var a=Screen.PrimaryScreen.WorkingArea;
        using(var ctx=CreateGraphics())zoom=test?1:Math.Min(ctx.DpiX/96,Math.Min((a.Width-40f)/W,(a.Height-80f)/H));
        ClientSize=new Size((int)(W*zoom),(int)(H*zoom));
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        for(int i=0;i<8;i++)if(File.Exists(Patch.Slot(i)))try{slots[i]=Patch.Read(Patch.Slot(i));}catch{Note("存档 "+(i+1)+" 无法读取，请检查配置文件。");}
        try{
            if(File.Exists(Patch.Slot(-1)))p=Patch.Read(Patch.Slot(-1));
            else if(File.Exists(Patch.Legacy)){
                p=Patch.Read(Patch.Legacy);p.name="原版 "+bus[p.dest];
                if(!File.Exists(Patch.Slot(0))){slots[0]=p.Copy();slots[0].Save(Patch.Slot(0));}
                p.Save(Patch.Slot(-1));
            }
        }catch(Exception e){Note("无法载入上次设置："+e.Message);}
        selected=Array.FindIndex(slots,s=>p.Same(s));
        timer.Tick+=Tick;timer.Start();
        Resize+=(s,e)=>Invalidate();
        MouseLeave+=(s,e)=>{hover=-1;Invalidate();};
        FormClosing+=(s,e)=>{timer.Stop();Stop();if(saveAt!=0)Persist();};
        FormClosed+=(s,e)=>{foreach(var f in fonts.Values)f.Dispose();timer.Dispose();tip.Dispose();};
    }
    void Note(string s){note=s;expires=Environment.TickCount+5500;Invalidate();}
    void Persist(){
        saveAt=0;
        try{p.Save(Patch.Slot(-1));}
        catch(Exception e){Note("自动保存失败："+e.Message);}
    }
    void Tick(object sender,EventArgs e){
        if(saveAt!=0&&Environment.TickCount-saveAt>=0)Persist();
        if(note!=""&&Environment.TickCount-expires>=0){note="";Invalidate();}
        if(live){
            int state=Audio.State(),v=Audio.Blocks();
            stall=previous==v?stall+1:0;previous=v;
            if(state<0||stall>14){Stop();Note(state<0?errors[-state]:"未收到音频，请检查引擎后重新连接。");}
        }
    }
    void Stop(){if(live)Audio.Disconnect();live=false;Invalidate();}
    void ToggleAudio(){
        if(live){Stop();Note("已断开。Voicemeeter 已恢复原始信号。");return;}
        try{
            Audio.SetPatch(p.g,p.mask);
            int rc=Audio.Connect();
            if(rc!=1){Note(errors[-rc]);return;}
            previous=stall=0;live=true;Note("路由已接通。关闭本窗口将停止矩阵处理。");
        }catch(Exception e){Note(e.Message);}
    }
    void Push(){undo.Push(p.Copy());}
    void Change(){
        if(live) Audio.SetPatch(p.g,p.mask);
        selected=Array.FindIndex(slots,s=>p.Same(s));saveAt=Environment.TickCount+330;Invalidate();
    }
    void Undo(){if(undo.Count>0){p=undo.Pop();Change();Note("已撤销上一步。");}}
    void Store(int i,string name=null){
        var q=p.Copy();q.name=name??(slots[i]!=null?slots[i].name:"方案 "+(i+1));
        q.Save(Patch.Slot(i));slots[i]=q;selected=i;
        Note("已快存 "+(i+1)+"  ·  "+q.name+"    右键名称可重命名");
    }
    void Recall(int i){
        if(slots[i]==null){Note("这是空位。点右侧保存图标，存入当前全部路由。");return;}
        Patch q=Patch.Read(Patch.Slot(i));Push();slots[i]=q;p=q.Copy();Change();selected=i;Note("已调用 "+q.name+"    可用撤销按钮返回");
    }
    void Rename(int i){
        if(slots[i]==null)return;
        string s=Ask("预设名称",slots[i].name,24);
        if(String.IsNullOrWhiteSpace(s))return;
        var q=slots[i].Copy();q.name=s.Trim();q.Save(Patch.Slot(i));slots[i]=q;Invalidate();
    }
    void Files(bool save){
        using(FileDialog f=save?(FileDialog)new SaveFileDialog():new OpenFileDialog()){
            Directory.CreateDirectory(Patch.Dir);f.InitialDirectory=Patch.Dir;f.Filter="矩阵配置 (*.xml)|*.xml";
            f.DefaultExt="xml";f.RestoreDirectory=true;
            if(save)f.FileName="Matrix-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".xml";
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            if(save){if(Enumerable.Range(-1,9).Any(i=>String.Equals(f.FileName,Patch.Slot(i),StringComparison.OrdinalIgnoreCase)))throw new IOException("请另取文件名，槽位请用快存按钮。");p.Save(f.FileName);Note("已导出全部路由。");return;}
            var q=Patch.Read(f.FileName,p);Push();p=q;Change();Note("已载入 "+Path.GetFileName(f.FileName));
        }
    }
    string Ask(string label,string value,int max){
        using(var f=new Form{Text=label,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
            StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(308,103),BackColor=panel,ShowInTaskbar=false}){
            var t=new TextBox{Text=value,MaxLength=max,Font=new Font("Microsoft YaHei UI",12),Bounds=new Rectangle(14,13,280,30)};
            var ok=new Button{Text="确定",DialogResult=DialogResult.OK,Bounds=new Rectangle(209,57,85,32),BackColor=mint,FlatStyle=FlatStyle.Flat};
            var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(115,57,85,32),BackColor=stroke,ForeColor=ink,FlatStyle=FlatStyle.Flat};
            f.Controls.AddRange(new Control[]{t,ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;
            f.Shown+=(s,e)=>t.SelectAll();
            return f.ShowDialog(this)==DialogResult.OK?t.Text:null;
        }
    }
    void Set(int r,int c,float v){
        int ix=p.Index(r,c);v=Math.Min(1,Math.Max(v,0));if(p.g[ix]==v)return;
        Push();p.g[ix]=v;Change();
        if(!p.On(p.dest)) Note("已编辑 "+bus[p.dest]+"，当前仍为直通。点总线左侧开关启用。");
    }
    // Hit IDs are shared by painting, mouse input and offline UI tests.
    int Hit(int x,int y){
        if(y>=18&&y<57&&x>=954&&x<1086)return 1;
        if(x>=24&&x<824&&y>=114&&y<161)return 10+(x-24)/100+((x-24)%100<40?10:0);
        if(x>=100&&x<820&&y>=183&&y<218)return 30+(x-100)/90;
        if(x>=X&&x<X+8*CW&&y>=Y&&y<Y+8*RH)return 100+(y-Y)/RH*8+(x-X)/CW;
        if(x>=862&&x<1076&&y>=134&&y<134+8*54)return 200+(y-134)/54+(x>=1031?10:0);
        if(y>=584&&y<622&&x>=862&&x<1076)return x<970?5:6;
        if(y>=90&&y<124&&x>=1025&&x<=1080)return 7;
        if(y>=633&&y<670&&x>=24&&x<342)return 40+(x-24)/106;
        return -1;
    }
    void Act(int id,bool right){
        if(id==1)ToggleAudio();
        else if(id==5||id==6)Files(id==6);
        else if(id==7){Directory.CreateDirectory(Patch.Dir);Process.Start("explorer.exe","\""+Patch.Dir+"\"");}
        else if(id>=10&&id<18){p.dest=p.src=id-10;saveAt=Environment.TickCount+350;}
        else if(id>=20&&id<28){Push();p.mask^=1<<(id-20);Change();}
        else if(id>=30&&id<38){p.src=id-30;saveAt=Environment.TickCount+350;}
        else if(id==40)Undo();
        else if(id==41){Push();for(int i=0;i<8;i++)for(int j=0;j<8;j++)p.g[p.Index(i,j)]=0;Change();Note("已清空当前来源的 8 × 8 矩阵。");}
        else if(id==42){Push();p.Reset(p.dest);p.src=p.dest;Change();Note("当前输出总线已恢复直通，跨总线混入已移除。");}
        else if(id>=100&&id<164){
            int r=(id-100)/8,c=(id-100)%8;float v=p.g[p.Index(r,c)];
            if(right){
                string s=Ask(bus[p.src]+" IN "+(c+1)+" → "+bus[p.dest]+" OUT "+(r+1)+"    增益 0–100 %",(v*100).ToString("0.##"),8);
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
        if(i>=0&&i<64)Set(i/8,i%8,p.g[p.Index(i/8,i%8)]+Math.Sign(e.Delta)*.05f);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        int i=HitAt(e);if(i==hover)return;hover=i;Cursor=i<0?Cursors.Default:Cursors.Hand;
        string msg="";
        if(i>=10&&i<18)msg="查看此输出的路由，其他总线继续运行";
        if(i>=20&&i<28)msg="独立启用或旁路 "+bus[i-20]+"，可以同时开启多条总线";
        if(i>=30&&i<38)msg="编辑来自 "+bus[i-30]+" 的信号，其他来源也会保留并相加";
        if(i>=200&&i<208)msg="单击直接调用，右键重命名";
        if(i>=210&&i<218)msg="保存所有总线并覆盖此槽，旧版本保留为 .bak";
        if(i==41)msg="清空当前来源到当前输出的所有连线";
        if(i==42)msg="重置当前输出的所有来源，恢复原始一对一映射";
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
        TextAt("Matrix 8×8",69,16,162,42,25,ink,true);
        Box(224,25,65,24,C(0x213e3a));TextAt("MULTI",224,25,65,24,12,mint,true,true);
        TextAt("Voicemeeter Potato",312,19,224,37,14,grey);
        int num=Enumerable.Range(0,8).Count(i=>p.On(i));
        Box(762,33,9,9,live?mint:warn,4);
        TextAt(live?"已连接  ·  "+num+" 条总线运行中":"离线编辑  ·  未接管音频",780,18,172,38,14,live?mint:warn);
        Box(954,18,132,38,live?dim:(hover==1?C(0x86f7de):mint),8);
        TextAt(live?"断开连接":"连接音频",954,18,132,38,15,live?ink:bg,true,true);
        Line(24,74,1086,74,stroke);
        TextAt("输出总线",24,81,102,30,16,ink,true);
        TextAt("左侧开关独立启用，点击名称切换编辑对象",123,81,430,30,13,grey);
        TextAt("已启用  "+num+" / 8",720,81,100,30,13,mint,true,true);
        for(int i=0;i<8;i++){
            int x=24+i*100;
            bool active=p.dest==i,on=p.On(i);
            Box(x,114,94,46,active?mint:hover==10+i?grey:stroke,8);
            Box(x+1,115,92,44,active?C(0x193633):panel,7);
            Box(x+9,129,28,16,on?mint:hover==20+i?grey:C(0x405065),8);
            Box(x+(on?23:11),131,12,12,on?bg:ink,6);
            TextAt(bus[i],x+41,114,46,45,18,active?mint:ink,true,true);
        }
        TextAt("输入来源",24,181,76,38,15,grey,true);
        for(int i=0;i<8;i++){
            int x=X+CW*i;bool a=p.src==i;
            Box(x,183,84,35,a?C(0x293e58):hover==30+i?dim:panel);
            TextAt(bus[i],x,183,84,35,15,a?cyan:grey,true,true);
            bool used=false;
            for(int r=0;r<8;r++)for(int c=0;c<8;c++)if(p.g[Patch.Id(p.dest,i,r,c)]>0)used=true;
            if(used)Box(x+68,198,5,5,a?cyan:mint,2);
        }
        TextAt(bus[p.src]+"  →  "+bus[p.dest],24,228,95,38,14,p.On(p.dest)?mint:warn,true);
        TextAt(p.On(p.dest)?(p.src==p.dest?"总线内路由":"跨总线混入"):"旁路中",24,254,77,20,12,p.On(p.dest)?grey:warn);
        bool risk=false;
        for(int i=0;i<8;i++){
            int x=X+i*CW,y=Y+i*RH;
            TextAt("IN "+(i+1),x,229,84,22,14,ink,true,true);
            TextAt(labels[i],x,251,84,20,12,grey,false,true);
            bool high=p.PeakSum(i)>1.00001;risk|=high;
            TextAt("OUT "+(i+1),24,y,66,36,14,high?warn:ink,true);
            if(high)Box(86,y+14,5,7,warn,2);
        }
        for(int i=0;i<64;i++){
            int r=i/8,c=i%8,x=X+c*CW,y=Y+r*RH;
            float v=p.g[p.Index(r,c)];bool h=hover==100+i;
            bool lit=hover>=100&&hover<164&&((hover-100)%8==c||(hover-100)/8==r);
            Color fill=v>0?(p.src==p.dest?C(0x19423e):C(0x24405f)):lit?dim:panel;
            if(h)Box(x,y,84,36,ink);
            Box(x+1,y+1,82,34,fill,5);
            if(v>0)Box(x+6,y+32,Math.Max(1,(int)(72*v)),2,p.src==p.dest?mint:cyan,0);
            TextAt(v==0?"–":(v*100).ToString("0.##")+"%",x,y,84,35,15,v>0?(p.src==p.dest?mint:cyan):h?ink:C(0x526277),v>0,true);
        }
        Btn(40,"撤销",24,633,98,35);Btn(41,"清空本页",130,633,98,35);Btn(42,"重置总线",236,633,98,35);
        TextAt("单击开关  ·  右键输入百分比  ·  滚轮微调 5%",360,633,463,35,14,grey,false,true);
        Box(849,87,237,582,panel,12);
        TextAt("快速预设",864,92,144,30,17,ink,true);
        TextAt("目录",1024,92,53,30,13,hover==7?ink:cyan,false,true);
        for(int i=0;i<8;i++){
            int y=134+i*54;bool a=selected==i;
            Box(862,y,166,46,a?C(0x1e4843):hover==200+i?C(0x34455a):dim,7);
            TextAt((i+1).ToString("00"),867,y,34,46,13,a?mint:grey,true,true);
            TextAt(slots[i]==null?"空位":slots[i].name,904,y,122,46,14,slots[i]==null?grey:a?mint:ink,true);
            Box(1032,y,42,46,hover==210+i?C(0x396060):dim,7);
            Color q=hover==210+i?mint:grey;
            Box(1045,y+15,16,16,q,2);Box(1048,y+15,9,6,dim,0);Box(1048,y+24,10,6,dim,1);
            Line(1055,y+16,1055,y+19,q);
        }
        Btn(5,"导入 XML",862,584,101,38);Btn(6,"导出 XML",973,584,101,38);
        TextAt("点击调用  ·  右键命名  ·  右侧快存",850,628,235,35,12,grey,false,true);
        string hint=risk?"橙色行的增益总和超过 100%，混音可能削波。":p.src!=p.dest?"跨总线取自矩阵前、主推子前的信号。其他来源仍会参与混音。":"切换编辑对象不会关闭其他总线。预设保存全部总线的路由和开关。";
        if(hover>=100&&hover<164){
            int r=(hover-100)/8,c=(hover-100)%8;
            hint=bus[p.src]+"  IN "+(c+1)+"   →   "+bus[p.dest]+"  OUT "+(r+1)+"      当前增益 "+(p.g[p.Index(r,c)]*100).ToString("0.##")+"%      该输出所有来源合计 "+(100*p.PeakSum(r)).ToString("0.##")+"%";
        }
        TextAt(note!=""?note:hint,24,675,1060,28,13,note!=""?cyan:risk?warn:grey);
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
            Check(p.Same(form.slots[0])&&p.mask==4&&p.dest==2&&p.g[p.Index(0,4)]==1&&p.g[p.Index(1,5)]==1,"Original import");
            form.Act(form.Hit(32,131),false);form.Act(form.Hit(86,130),false);
            form.Act(form.Hit(200,285),false);
            Check(form.p.g[1]==1&&form.p.mask==5,"Two buses");
            form.Act(form.Hit(290,125),false);form.Act(form.Hit(135,190),false);
            form.Set(3,0,.15f);form.Set(3,1,.15f);
            Check(form.p.g[Patch.Id(2,2,0,4)]==1,"Preserve A3");
            form.Act(form.Hit(1040,205),false);
            var q=form.p.Copy();
            form.Act(200,false);Check(form.p.mask==4&&form.p.Same(form.slots[0]),"Recall slot 1");
            form.Act(201,false);Check(form.p.Same(q),"Recall slot 2");
            form.Act(42,false);Check(form.p.g[Patch.Id(2,0,3,0)]==0,"Reset");
            form.Act(40,false);Check(form.p.Same(q),"Undo");
            form.Store(1,"多总线测试");Check(File.Exists(Patch.Slot(1)+".bak"),"Backup");
            form.Persist();Check(Patch.Read(Patch.Slot(-1)).Same(q),"Reload");
            form.Recall(0);form.note="";
            using(var bmp=new Bitmap(W,H))using(var surface=Graphics.FromImage(bmp)){form.OnPaint(new PaintEventArgs(surface,new Rectangle(0,0,W,H)));bmp.Save("obj/preview.png");}
            Audio.SetPatch(form.p.g,form.p.mask);
            Check(Audio.State()==0,"Offline");
        }
        Check(File.ReadAllBytes(Patch.Legacy).SequenceEqual(original),"Original unchanged");
        File.WriteAllText("obj/test.log","OK: import, switch, multi, cross-send, undo, save, backup, reload, original unchanged, offline DLL.");
    }
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread] static int Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(args.Contains("--test")){
            try{Tests();return 0;}catch(Exception e){File.WriteAllText("obj/test.log",e.ToString());return 1;}
        }
        bool first;
        using(var mutex=new System.Threading.Mutex(true,"Local\\Matrix8x8MultiDesktop",out first)){
            if(!first){MessageBox.Show("Matrix 8×8 Multi 已经打开。");return 0;}
            Application.Run(new Desk(false));
        }
        return 0;
    }
}
