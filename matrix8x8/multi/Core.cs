using System;
using System.IO;
using System.Threading;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;

// A single session owns the active patch, undo history and OUT callback.
// Invoked by MatrixCore, or by the CLI under the exclusive offline lock.
sealed partial class Session : IDisposable {
    internal Patch p=new Patch();
    internal readonly Patch[] slots=new Patch[8];
    Stack<Patch> undo=new Stack<Patch>();
    internal int selected=-1;
    internal bool live,exiting;
    int lastBlock,lastActivity;
    string warning="";
    static readonly string[] bus=Patch.buses;
    static readonly string[] errors={"","找不到 VoicemeeterRemote64.dll。","请先启动 Voicemeeter Potato。","此版本仅支持 Voicemeeter Potato。",
        "输出接口被占用。请退出原版 Matrix 8 或其他占用 OUT 的插件。","音频流启动失败。","音频引擎已变更，请重新连接。","声道数量异常，已断开。"};
    internal Session(){
        for(int i=0;i<8;i++)if(File.Exists(Patch.Slot(i))){
            try{slots[i]=Patch.Read(Patch.Slot(i));}
            catch(Exception e){warning="预设 "+(i+1)+" 无法读取："+e.Message;}
        }
        if(File.Exists(Patch.Slot(-1)))p=Patch.Read(Patch.Slot(-1));
        else if(File.Exists(Patch.Legacy)){
            p=Patch.Read(Patch.Legacy);p.name="原版 "+bus[p.page];
            if(!File.Exists(Patch.Slot(0))){slots[0]=p.Copy();slots[0].Save(Patch.Slot(0));}
            p.Save(Patch.Slot(-1));
        }
        ReadAuto();
        selected=Array.FindIndex(slots,s=>p.Same(s));
    }
    long loginRetry=-1;
    internal void ConnectAtLogin(){
        if(live)return;
        try{Connect();loginRetry=-1;}
        catch(InvalidOperationException e){
            warning=e.Message+" 登录启动正在等待连接。";
            loginRetry=clock.ElapsedMilliseconds+3000;
        }
    }
    internal void CheckAudio(){
        if(!live&&loginRetry>=0&&clock.ElapsedMilliseconds>=loginRetry)ConnectAtLogin();
        if(!live)return;
        int state=Audio.State(),blocks=Audio.Blocks();
        if(lastBlock!=blocks){lastActivity=Environment.TickCount;lastBlock=blocks;}
        if(state<0||Environment.TickCount-lastActivity>2600){
            warning=state<0?errors[-state]:"音频流中断，请执行 connect 重新连接。";
            Disconnect();
        }else Poll();
    }
    void Connect(){
        if(live)return;
        Audio.SetPatch(p.g);
        int rc=Audio.Connect();
        if(rc!=1)throw new InvalidOperationException(errors[-rc]);
        live=true;
        var sw=Stopwatch.StartNew();
        while(Audio.Blocks()==0&&Audio.State()==1&&sw.ElapsedMilliseconds<1800)Thread.Sleep(10);
        lastBlock=Audio.Blocks();lastActivity=Environment.TickCount;
        if(lastBlock==0||Audio.State()!=1){
            int st=Audio.State();Disconnect();
            throw new InvalidOperationException(st<0?errors[-st]:"未收到 Voicemeeter 音频回调。");
        }
        warning="";
    }
    void Disconnect(){if(live){ResetDetector();Audio.Disconnect();}live=false;}
    public void Dispose(){Disconnect();}
    void Push(){if(undo.Count>=256)undo=new Stack<Patch>(undo.Take(128).Reverse());undo.Push(p.Copy());}
    void Store(int i,string name){
        var q=p.Copy();q.name=name??(slots[i]!=null?slots[i].name:"方案 "+(i+1));
        q.Save(Patch.Slot(i));slots[i]=q;selected=i;
    }
}

static class Core {
    public static int Main(string[] args){
        if(args.Length==2&&args[0]=="--login"&&args[1]=="core"){
            try{return Cli.Send(new[]{"start","--login"}).StartsWith("{\"ok\":true",StringComparison.Ordinal)?0:1;}
            catch{return 1;}
        }
        if(args.Length!=1||args[0]!="--serve")return 2;
        using(var gate=new Mutex(false,Cli.Gate)){
            if(!Cli.Own(gate,0))return 3;
            try{Cli.Serve();return 0;}
            catch(Exception e){Debug.WriteLine(e);return 1;}
            finally{gate.ReleaseMutex();}
        }
    }
}
