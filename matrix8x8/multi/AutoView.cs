using System;
using System.Drawing;
using System.Windows.Forms;
using System.Globalization;
using System.Collections.Generic;

sealed partial class Desk {
    sealed class AutoInfo {
        public AutoSettings settings=new AutoSettings();
        public bool locked{get;set;}
        public string state{get;set;}
        public string route{get;set;}
        public int remainingMs{get;set;}
        public int activeMask{get;set;}
    }
    AutoInfo auto=new AutoInfo();
    AutoDialog autoWindow;
    bool BassMode{get{return auto.settings.enabled&&auto.settings.mode=="sub";}}
    bool Blocked{get{return BassMode&&p.g[Patch.Id(2,3,3)]==0;}}
    bool DirectBass{get{return BassMode&&(p.g[Patch.Id(2,3,0)]>0||p.g[Patch.Id(2,3,1)]>0);}}
    bool FilterRoute{get{return live&&BassMode&&!Blocked&&auto.route=="upmix";}}
    Color AutoColor{get{return auto.state=="paused"||Blocked||DirectBass?warn:auto.settings.enabled?mint:grey;}}
    string AutoLabel(){
        string delay=auto.remainingMs>0?" "+((auto.remainingMs+999)/1000)+" s":"";
        switch(auto.state){
            case "off":return "关闭";
            case "offline":return "等待连接";
            case "paused":return "已暂停";
            case "silent":return auto.locked?"静音解锁"+delay:"静音保持";
            case "locked":case "multichannel":return "原生锁定";
            case "pending":return "等待上混"+delay;
            case "stereo":return Blocked?"补偿通路关闭":BassMode?"A3 低音补偿":"上混预设";
            default:return "监听中";
        }
    }
    string AutoSummary(){
        var cfg=auto.settings;
        string prefix=cfg.source+"  ·  "+AutoLabel();
        if(!cfg.enabled||!live||auto.state=="paused")return prefix;
        if(Blocked)return prefix+"  ·  A3 IN 4 → OUT 4 为 0%";
        if(!BassMode)return prefix+"  ·  "+(selected<0?"当前矩阵":"当前预设 "+(selected+1).ToString("00"));
        if(FilterRoute)return prefix+"  ·  L + R → A3 OUT 4  ·  "+cfg.hz+" Hz  /  "+cfg.gain+" dB";
        return prefix+"  ·  A3 未加低频";
    }
    void DrawAutoStatus(){
        Box(350,569,470,35,hover==8?C(0x344556):AutoColor==warn?C(0x382e25):C(0x193633));
        TextAt(AutoSummary(),354,569,462,35,13,AutoColor,true,true);
    }
    void AutoHeader(){
        bool on=auto.settings.enabled;
        Color accent=AutoColor;
        Box(501,18,245,38,hover==8?C(0x344556):on?C(0x193633):dim,8);
        Box(514,33,8,8,accent,4);
        TextAt("自动上混",531,18,75,38,15,ink,true);
        TextAt(AutoLabel(),607,18,111,38,13,accent,false,true);
        TextAt("›",723,15,22,39,20,grey,true);
    }
    sealed class AutoDialog:Form {
        readonly ComboBox mode=new ComboBox(),source=new ComboBox(),native=new ComboBox(),mix=new ComboBox();
        readonly NumericUpDown threshold=new NumericUpDown(),wait=new NumericUpDown(),unlock=new NumericUpDown(),freq=new NumericUpDown(),gain=new NumericUpDown();
        readonly Label heading=new Label(),detail=new Label(),status;
        readonly Dictionary<Control,Label> captions=new Dictionary<Control,Label>();
        readonly Timer helpTimer=new Timer{Interval=45};
        readonly string[] names;
        readonly Button apply,off,cancel;
        internal string[] command;
        Label Caption(string text,int x,int y,int w,Color col){
            var l=new Label{Text=text,Bounds=new Rectangle(x,y,w,26),ForeColor=col,TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(l);return l;
        }
        void Field(Control v,string label,int x,int y,int w){
            captions.Add(v,Caption(label,x,y,w,grey));
            v.Bounds=new Rectangle(x,y+30,w,30);v.BackColor=dim;v.ForeColor=ink;
            var cb=v as ComboBox;
            if(cb!=null){cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.FlatStyle=FlatStyle.Flat;}
            Controls.Add(v);
        }
        void Num(NumericUpDown n,string title,int x,int y,int w,int lo,int hi,int value,bool seconds=false){
            Field(n,title,x,y,w);
            n.Minimum=lo;n.Maximum=hi;n.DecimalPlaces=seconds?1:0;
            n.Increment=seconds?.5m:1;
            n.Value=seconds?value/1000m:value;
        }
        Button ActionButton(string name,int x,int w,Color color){
            var b=new Button{Text=name,Bounds=new Rectangle(x,462,w,38),FlatStyle=FlatStyle.Flat,BackColor=color,ForeColor=color==mint?bg:ink};
            b.FlatAppearance.BorderSize=0;Controls.Add(b);captions.Add(b,null);return b;
        }
        // Numeric editors have child windows and disabled controls don't receive MouseEnter.
        // Hit-test the scaled bounds of the whole field, including its caption and arrows.
        Control HelpTarget(Point point){
            foreach(var pair in captions){
                var cb=pair.Key as ComboBox;
                if(cb!=null&&cb.DroppedDown)return cb;
            }
            foreach(var pair in captions){
                Rectangle bounds=pair.Key.Bounds;
                if(pair.Value!=null)bounds=Rectangle.Union(bounds,pair.Value.Bounds);
                if(bounds.Contains(point))return pair.Key;
            }
            return null;
        }
        string Explanation(Control field){
            if(field==mode)return "“A3 低音补偿”只给低音炮补低频，后环绕保持原样。“切换整套预设”会同时切换全部 8 个 BUS 的路由。";
            if(field==source)return "选择播放软件使用的虚拟输入。VAIO、AUX、VAIO3 分别对应三条虚拟输入。检测读取推子前的电平，调推子不会改变判断。";
            if(field==threshold)return "声道达到这个电平就算有声。数值越低越灵敏，例如 −60 比 −50 更容易检测到微弱声音。底噪触发误判时可适当调高。";
            if(field==wait)return "解除锁定后，只有左声道或右声道持续有声达到这段时间才上混。全静音会重新计时。调长可减少电影对白期间的误切。";
            if(field==unlock)return "8 路电平连续低于门限这么久，才解除原生锁定。静音时保持当前路由，恢复播放后再判断。调长可避免短暂停顿解锁。";
            if(field==freq)return "控制送给 A3 低音炮的频率范围。高于这个频率的声音会逐渐衰减。可先用 120 Hz，调低会减少送入的中低频。";
            if(field==gain)return "只调节从左右声道补到 A3 OUT 4 的低音，不改变原生 LFE。越接近 0 dB，补偿越响。建议从 −12 dB 开始。";
            if(field==native)return "第 3–8 路中任一路达到门限时，立即调用这套多声道路由并锁定。请选择已保存的槽位，且与上混预设不同。";
            if(field==mix)return "只有前方左右声道活动并达到等待时间后，调用这套立体声上混路由。请选择另一个已保存的槽位，空位不能调用。";
            if(field==off)return "立即关闭自动检测和低音补偿，保留当前矩阵。已保存的预设和上次使用的参数都会保留。";
            if(field==cancel)return "放弃本次修改并返回主窗口。当前的自动上混设置和音频路由保持不变。";
            if(field==apply)return apply.Enabled?"保存参数并重新开始检测。尚未接通音频时，请回到主窗口点“连接音频”。关闭窗口后后台仍会继续工作。":
                "请为原生和上混选择两个不同的已保存槽位。若只有一份预设，先回到主窗口保存第二份。";
            if(mode.SelectedIndex==0)return "请将所选输入送到 A3，保留 IN 4 → OUT 4。左右声道经低通后只补到 OUT 4，后环绕保持原样。";
            return apply.Enabled?"检测到多声道时立即调用原生预设。手动调用预设会关闭自动上混，手动编辑路由会暂停自动切换。":
                "请为原生和上混选择两个不同的已保存槽位。空位需要先在主窗口保存预设。";
        }
        Control currentHelp;
        void ShowHelp(Point point,bool force=false){
            var field=HelpTarget(point);
            if(!force&&currentHelp==field)return;
            currentHelp=field;
            bool invalid=!apply.Enabled&&(field==null||field==apply||field==native||field==mix);
            string title=field==null?(apply.Enabled?mode.Text:"请检查预设"):
                captions[field]==null?field.Text:captions[field].Text.Split('/')[0].Trim();
            if(field!=null&&!field.Enabled&&field!=apply)
                title+=field==freq||field==gain?"  ·  仅用于 A3 低音补偿":"  ·  仅用于切换整套预设";
            heading.ForeColor=invalid?warn:cyan;
            heading.Text=title;
            detail.Text=Explanation(field);
        }
        internal void UpdateStatus(Desk owner){
            status.Text="当前  ·  "+owner.AutoSummary();
            status.ForeColor=owner.AutoColor;
        }
        internal void TestHelp(){
            foreach(var pair in captions){
                var c=pair.Key;
                var pt=new Point(c.Right-3,c.Top+c.Height/2);
                ShowHelp(pt);
                Check(currentHelp==c&&detail.Text.Length>0&&detail.Text!=Explanation(null),"Field help "+heading.Text);
                if(pair.Value!=null)Check(HelpTarget(pair.Value.Location)==c,"Caption help");
            }
            ShowHelp(Point.Empty);
            Check(detail.Text==Explanation(null),"Default explanation");
            mode.SelectedIndex=1;
            ShowHelp(freq.Location);
            Check(!freq.Enabled&&heading.Text.Contains("仅用于"),"Disabled field help");
            ShowHelp(Point.Empty);
            Check(!apply.Enabled&&heading.ForeColor==warn,"Restore preset warning");
            mode.SelectedIndex=0;
            ShowHelp(threshold.Location);
        }
        protected override void Dispose(bool disposing){
            if(disposing)helpTimer.Dispose();
            base.Dispose(disposing);
        }
        void RefreshMode(){
            bool sub=mode.SelectedIndex==0;
            freq.Enabled=gain.Enabled=sub;
            native.Enabled=mix.Enabled=!sub;
            bool valid=sub||(native.SelectedIndex!=mix.SelectedIndex&&names[native.SelectedIndex]!=null&&names[mix.SelectedIndex]!=null);
            apply.Enabled=valid;
            ShowHelp(Visible?PointToClient(MousePosition):Point.Empty,true);
        }
        internal AutoDialog(AutoInfo info,string[] slots){
            names=slots;
            var cfg=info.settings;
            Text="自动上混  ·  Matrix8x8 Plus";FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;MinimizeBox=MaximizeBox=ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;BackColor=bg;ForeColor=ink;
            ClientSize=new Size(578,522);
            Font=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
            var title=Caption("自动上混",22,15,99,ink);title.Font=new Font(Font.FontFamily,20,FontStyle.Bold,GraphicsUnit.Pixel);
            status=Caption("",122,15,434,grey);status.TextAlign=ContentAlignment.MiddleRight;
            status.Font=new Font(Font.FontFamily,12,GraphicsUnit.Pixel);
            Caption("检测到第 3–8 路有声就锁定原生，连续静音后才重新判断。",22,47,542,grey);
            Field(mode,"处理方式",23,80,259);mode.Items.AddRange(new object[]{"A3 低音补偿","切换整套预设"});
            Field(source,"检测来源 · 推子前",297,80,258);source.Items.AddRange(AutoSettings.Sources);
            source.SelectedItem=cfg.source;mode.SelectedIndex=cfg.mode=="sub"?0:1;
            Num(threshold,"活动门限  /  dBFS",23,154,165,-100,-10,cfg.threshold);
            Num(wait,"上混等待  /  秒",205,154,165,0,600,cfg.hold,true);
            Num(unlock,"静音解锁  /  秒",387,154,168,0,600,cfg.reset,true);
            wait.Minimum=unlock.Minimum=.1m;
            Num(freq,"低通频率  /  Hz",23,228,259,40,180,cfg.hz);
            Num(gain,"补偿增益  /  dB",297,228,258,-36,0,cfg.gain);
            Field(native,"原生预设",23,302,259);Field(mix,"上混预设",297,302,258);
            for(int i=0;i<8;i++){
                string item=(i+1).ToString("00")+"    "+(names[i]??"空位");
                native.Items.Add(item);mix.Items.Add(item);
            }
            native.SelectedIndex=cfg.native-1;mix.SelectedIndex=cfg.upmix-1;
            heading.Bounds=new Rectangle(23,374,532,27);heading.BackColor=panel;
            heading.Padding=new Padding(10,3,10,0);heading.TextAlign=ContentAlignment.MiddleLeft;
            detail.Bounds=new Rectangle(23,401,532,49);detail.BackColor=panel;detail.ForeColor=ink;
            detail.Padding=new Padding(10,0,10,3);
            Controls.Add(heading);Controls.Add(detail);
            off=ActionButton("关闭自动上混",23,135,dim);
            off.Click+=(s,e)=>{command=new[]{"auto","off"};DialogResult=DialogResult.OK;};
            cancel=ActionButton("取消",312,94,dim);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            var save=ActionButton("保存并启用",419,136,mint);apply=save;
            save.Click+=(s,e)=>{
                var a=new List<string>{"auto",mode.SelectedIndex==0?"sub":"presets"};
                if(mode.SelectedIndex==1){a.Add((native.SelectedIndex+1).ToString());a.Add((mix.SelectedIndex+1).ToString());}
                a.AddRange(new[]{"--source",source.Text,"--threshold",threshold.Value.ToString("0"),"--hold",(wait.Value*1000).ToString("0"),
                    "--reset",(unlock.Value*1000).ToString("0"),"--hz",freq.Value.ToString("0"),"--gain",gain.Value.ToString("0")});
                command=a.ToArray();DialogResult=DialogResult.OK;
            };
            mode.SelectedIndexChanged+=(s,e)=>RefreshMode();
            native.SelectedIndexChanged+=(s,e)=>RefreshMode();mix.SelectedIndexChanged+=(s,e)=>RefreshMode();RefreshMode();
            using(var ctx=CreateGraphics()){
                var area=Screen.PrimaryScreen.WorkingArea;
                float factor=Math.Max(.7f,Math.Min(ctx.DpiX/96f,Math.Min((area.Width-30f)/578,(area.Height-70f)/522)));
                if(Math.Abs(factor-1)>.01)Scale(new SizeF(factor,factor));
            }
            helpTimer.Tick+=(s,e)=>ShowHelp(PointToClient(MousePosition));
            Shown+=(s,e)=>helpTimer.Start();
        }
    }
    void EditAuto(){
        var names=Array.ConvertAll(slots,q=>q==null?null:q.name);
        using(var f=new AutoDialog(auto,names)){
            autoWindow=f;
            try{
                f.UpdateStatus(this);
                if(f.ShowDialog(this)!=DialogResult.OK)return;
            }finally{autoWindow=null;}
            Apply(f.command);
            Note(auto.settings.enabled?"自动上混已启用。设置会随核心重新加载。":"自动上混已关闭。");
        }
    }
}
