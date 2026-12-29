using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Web.Script.Serialization;

sealed class AutoSettings {
    public bool enabled=false;
    public string mode="sub",source="VAIO";
    public int native=1,upmix=2,hold=15000,reset=5000,hz=120,gain=-12;
    public AutoSettings Copy(){return (AutoSettings)MemberwiseClone();}
    public static readonly string[] Sources={"VAIO","AUX","VAIO3"};
    public static string FileName{get{return Path.Combine(Patch.Dir,"AutoMix.json");}}
    public void Validate(){
        if((mode!="sub"&&mode!="presets")||Array.IndexOf(Sources,source)<0||
            native<1||native>8||upmix<1||upmix>8||native==upmix||
            hold<100||hold>600000||
            reset<100||reset>600000||hz<40||hz>180||gain< -36||gain>0)
            throw new ArgumentException("请检查输入、两个不同的预设、等待和解锁 100–600000 ms、低通 40–180 Hz、增益 -36 至 0 dB。");
    }
    public string[] EnableCommand(){
        Validate();
        var a=new List<string>{"auto",mode};
        if(mode=="presets"){a.Add(native.ToString());a.Add(upmix.ToString());}
        a.AddRange(new[]{"--source",source,"--hold",hold.ToString(),
            "--reset",reset.ToString(),"--hz",hz.ToString(),"--gain",gain.ToString()});
        return a.ToArray();
    }
    public void Save(){Write(FileName,this,true);}
    internal static void Write(string path,object value,bool replace){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(value));
            if(replace&&File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

// Named profiles are parameter templates. They never store a matrix or the live on/off flag.
static class AutoProfiles {
    static string Folder{get{return Path.Combine(Patch.Dir,"AutoProfiles");}}
    static string PathFor(string name){
        if(String.IsNullOrWhiteSpace(name)||name.Length>24||name.Trim()!=name||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new ArgumentException("配置名应为 1–24 个有效文件名字符，首尾不能有空格。");
        return Path.Combine(Folder,"mix-"+name+".json");
    }
    internal static string[] Names(){
        if(!Directory.Exists(Folder))return new string[0];
        return Directory.GetFiles(Folder,"mix-*.json").Where(x=>Path.GetExtension(x).Equals(".json",StringComparison.OrdinalIgnoreCase))
            .Select(x=>Path.GetFileNameWithoutExtension(x).Substring(4)).OrderBy(x=>x).ToArray();
    }
    internal static AutoSettings Read(string name){
        string file=PathFor(name);
        if(!File.Exists(file))throw new ArgumentException("上混配置不存在。");
        var c=new JavaScriptSerializer().Deserialize<AutoSettings>(File.ReadAllText(file));
        if(c==null)throw new InvalidDataException("上混配置为空。");
        c.Validate();return c;
    }
    internal static void Store(string name,AutoSettings c,bool replace){
        c.Validate();string file=PathFor(name);
        if(!replace&&File.Exists(file))throw new ArgumentException("已有同名配置，请换一个名称或使用“更新”。");
        AutoSettings.Write(file,new {c.mode,c.source,c.native,c.upmix,c.hold,c.reset,c.hz,c.gain},replace);
    }
    internal static void Remove(string name){
        string path=PathFor(name);
        File.Move(path,path+"."+DateTime.UtcNow.Ticks+".bak");
    }
}

sealed class Activity {
    public bool locked;
    public int mask,lockMask;
    public string state="waiting";
    public long remaining;
    long silent=-1,front=-1,last=-1;
    // Return -1 to keep the current route, 0 for native and 1 for stereo upmix.
    internal int Step(int bits,long now,AutoSettings cfg){
        if(last>=0&&now-last>450){front=silent=-1;} // Never count missing observations as silence.
        last=now;remaining=0;mask=bits;
        if(bits==0){
            front=-1;
            if(silent<0)silent=now;
            if(locked){
                remaining=Math.Max(0,cfg.reset-(now-silent));
                if(remaining==0){locked=false;lockMask=0;}
            }
            state="silent";return -1;
        }
        silent=-1;
        if((bits&~3)!=0){locked=true;lockMask=bits&~3;front=-1;state="multichannel";return 0;}
        if(locked){state="locked";return 0;}
        if(front<0)front=now;
        remaining=Math.Max(0,cfg.hold-(now-front));
        state=remaining==0?"stereo":"pending";
        return remaining==0?1:-1;
    }
}

sealed partial class Session {
    AutoSettings config=new AutoSettings();
    Activity activity=new Activity();
    bool paused=false;
    int applied=-1;
    long lastPoll=-100;
    readonly Stopwatch clock=Stopwatch.StartNew();
    internal int PollMs{get{return live&&config.enabled&&!paused?45:300;}}
    void ReadAuto(){
        if(!File.Exists(AutoSettings.FileName))return;
        try{
            var candidate=new JavaScriptSerializer().Deserialize<AutoSettings>(File.ReadAllText(AutoSettings.FileName));
            candidate.Validate();ValidateSlots(candidate);config=candidate;
        }catch(Exception e){warning="自动上混配置未启用，"+e.Message;}
    }
    void ValidateSlots(AutoSettings c){
        if(c.enabled&&c.mode=="presets")
            Require(slots[c.native-1]!=null&&slots[c.upmix-1]!=null,"请先保存原生和上混两份预设。");
    }
    void ResetDetector(){
        if(live)Audio.SetBass(config.hz,0);
        activity=new Activity();lastPoll=-100;applied=-1;paused=false;
    }
    void ManualChange(){
        if(config.enabled&&config.mode=="presets"){paused=true;applied=-1;}
    }
    void Poll(){
        if(!live||!config.enabled||paused)return;
        long now=clock.ElapsedMilliseconds;
        if(now-lastPoll<35)return;
        lastPoll=now;
        try{
            int bits=Audio.NonzeroInputMask(Array.IndexOf(AutoSettings.Sources,config.source));
            if(bits<0)throw new IOException("无法读取输入电平。");
            int decision=activity.Step(bits,now,config);
            if(decision<0||decision==applied)return;
            if(config.mode=="sub"){
                Audio.SetBass(config.hz,decision==1?(float)Math.Pow(10,config.gain/20.0):0);
            }else{
                int i=(decision==1?config.upmix:config.native)-1;
                var q=slots[i].Copy();
                q.page=p.page;
                if(!p.Same(q))CommitCommand(q,i,false,true);
                else selected=i;
            }
            applied=decision;
        }catch(Exception e){
            ResetDetector();paused=true;warning="自动上混已暂停，"+e.Message;
        }
    }
    object AutoStatus(){
        return new {settings=config,detection="nonzero",locked=activity.locked,activeMask=activity.mask,lockMask=activity.lockMask,
            state=!config.enabled?"off":paused?"paused":!live?"offline":activity.state,
            remainingMs=activity.remaining,route=applied<0?"hold":applied==1?"upmix":"native"};
    }
    void ConfigureAuto(string[] a){
        if(a.Length==1||(a.Length==2&&a[1]=="status"))return;
        string action=a[1].ToLowerInvariant();
        if(action=="resume"||action=="pause"){
            Require(a.Length==2&&config.enabled&&live,"请先启用自动上混并连接音频。");
            ResetDetector();paused=action=="pause";warning="";return;
        }
        AutoSettings c=config.Copy();int start=2;bool legacyThreshold=false;
        if(action=="off"){Require(a.Length==2,"auto off");c.enabled=false;}
        else if(action=="on"||action=="sub"){c.enabled=true;if(action=="sub")c.mode="sub";}
        else if(action=="presets"){
            Require(a.Length>=4,"auto presets 原生槽位 上混槽位");c.enabled=true;c.mode="presets";
            c.native=Channel(a[2])+1;c.upmix=Channel(a[3])+1;start=4;
        }else throw new ArgumentException("auto status | sub | presets 1 2 | on | off | pause | resume");
        for(int i=start;i<a.Length;i+=2){
            Require(i+1<a.Length,"未提供 "+a[i]+" 的值");
            string v=a[i+1];
            if(a[i]=="--source"){c.source=v.ToUpperInvariant();continue;}
            int n;Require(int.TryParse(v,NumberStyles.Integer,Inv,out n),"参数需要整数");
            switch(a[i]){
                case "--threshold":
                    Require(n>=-100&&n<=-10,"旧版 --threshold 参数已停用，请去掉该参数。");
                    legacyThreshold=true;break;
                case "--hold":c.hold=n;break;
                case "--reset":c.reset=n;break;
                case "--hz":c.hz=n;break;
                case "--gain":c.gain=n;break;
                default:throw new ArgumentException("未知参数 "+a[i]);
            }
        }
        c.Validate();ValidateSlots(c);c.Save();config=c;ResetDetector();
        warning=legacyThreshold?"已忽略旧版 --threshold 参数，任意非零电平均算有声。":"";
    }
}
