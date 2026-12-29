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
    string AutoLabel(){
        string delay=auto.remainingMs>0?" "+((auto.remainingMs+999)/1000)+" s":"";
        switch(auto.state){
            case "off":return "关闭";
            case "offline":return "等待连接";
            case "paused":return "已暂停";
            case "silent":return auto.locked?"静音解锁"+delay:"静音保持";
            case "locked":case "multichannel":return "原生锁定";
            case "pending":return "等待上混"+delay;
            case "stereo":return auto.settings.mode=="sub"?"A3 补低频":"上混预设";
            default:return "监听中";
        }
    }
    void AutoHeader(){
        bool on=auto.settings.enabled;
        Color accent=auto.state=="paused"?warn:on?mint:grey;
        Box(501,18,245,38,hover==8?C(0x344556):on?C(0x193633):dim,8);
        Box(514,33,8,8,accent,4);
        TextAt("自动上混",531,18,75,38,15,ink,true);
        TextAt(AutoLabel(),607,18,111,38,13,accent,false,true);
        TextAt("›",723,15,22,39,20,grey,true);
    }
    sealed class AutoDialog:Form {
        readonly ComboBox mode=new ComboBox(),source=new ComboBox(),native=new ComboBox(),mix=new ComboBox();
        readonly NumericUpDown threshold=new NumericUpDown(),wait=new NumericUpDown(),unlock=new NumericUpDown(),freq=new NumericUpDown(),gain=new NumericUpDown();
        readonly Label detail=new Label();
        readonly string[] names;
        readonly Button apply=new Button();
        internal string[] command;
        Label Caption(string text,int x,int y,int w,Color col){
            var l=new Label{Text=text,Bounds=new Rectangle(x,y,w,26),ForeColor=col,TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(l);return l;
        }
        void Field(Control v,string label,int x,int y,int w){
            Caption(label,x,y,w,grey);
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
            b.FlatAppearance.BorderSize=0;Controls.Add(b);return b;
        }
        void RefreshMode(){
            bool sub=mode.SelectedIndex==0;
            freq.Enabled=gain.Enabled=sub;
            native.Enabled=mix.Enabled=!sub;
            bool valid=sub||(native.SelectedIndex!=mix.SelectedIndex&&names[native.SelectedIndex]!=null&&names[mix.SelectedIndex]!=null);
            apply.Enabled=valid;
            detail.ForeColor=valid?cyan:warn;
            detail.Text=sub?"A3 输入 1、2 混合后低通，仅补到 OUT 4。请将所选输入送到 A3，保持该页原有的 LFE 映射。":
                valid?"检测到多声道时立即调用原生预设。手动修改路由或调用预设会暂停自动切换。":"请先在主窗口保存两个不同槽位的预设，分别用于原生和上混。";
        }
        internal AutoDialog(AutoInfo info,string[] slots){
            names=slots;
            var cfg=info.settings;
            Text="自动上混  ·  Matrix8x8 Plus";FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;MinimizeBox=MaximizeBox=ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;BackColor=bg;ForeColor=ink;
            ClientSize=new Size(578,522);
            Font=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
            var title=Caption("自动上混",22,15,280,ink);title.Font=new Font(Font.FontFamily,20,FontStyle.Bold,GraphicsUnit.Pixel);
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
            detail.Bounds=new Rectangle(23,382,530,68);Controls.Add(detail);
            var off=ActionButton("关闭自动上混",23,135,dim);
            off.Click+=(s,e)=>{command=new[]{"auto","off"};DialogResult=DialogResult.OK;};
            var cancel=ActionButton("取消",312,94,dim);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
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
        }
    }
    void EditAuto(){
        var names=Array.ConvertAll(slots,q=>q==null?null:q.name);
        using(var f=new AutoDialog(auto,names)){
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            Apply(f.command);
            Note(auto.settings.enabled?"自动上混已启用。设置会随核心重新加载。":"自动上混已关闭。");
        }
    }
}
