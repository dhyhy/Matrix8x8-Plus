using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Text;
using System.Diagnostics;
using System.Web.Script.Serialization;

static class Cli {
    internal static readonly string Gate=@"Local\Matrix8x8MultiDesktop";
    static readonly SecurityIdentifier User=WindowsIdentity.GetCurrent().User;
    static readonly string Pipe="Matrix8x8.Multi.2."+User.Value+"."+Process.GetCurrentProcess().SessionId;
    static Cli(){
#if CLI_TEST
        var root=Environment.GetEnvironmentVariable("MATRIX_TEST_DIR");
        if(String.IsNullOrEmpty(root))throw new InvalidOperationException("Missing test folder");
        Patch.Dir=root;Patch.Legacy=Path.Combine(root,"legacy.xml");
        string suffix=Path.GetFileName(root);
        Gate+="."+suffix;Pipe+="."+suffix;
#endif
    }
    const string Help=@"MatrixCLI  •  Matrix8x8 Plus
  auto status                   查看自动上混设置、当前状态和倒计时
  auto sub                      A3 低音补偿，保留原有后环绕
  auto presets 1 2              1 号原生，2 号上混
  auto off / on                 禁用或重新启用上次模式
  auto pause / resume           临时暂停或重置检测
  auto list                     列出单独保存的上混配置
  auto save 名称                 只保存当前上混参数
  auto load 名称                 调用参数并启用自动上混
  auto sub --source VAIO --hold 15000 --reset 5000 --hz 120 --gain -12
  以推子前的非零电平判定活动。activeMask 表示当前有声的通道，lockMask 表示最近触发原生锁定的通道。
  start                         启动后台核心并接通 Voicemeeter
  startup status                查看本用户登录启动方式
  startup tray / window / core  登录时启动托盘、主窗口或纯后台，并自动连接音频
  startup off                   取消登录启动
  start --offline               启动核心，暂不接通音频，已连接时保持原状
  stop                          断开音频并退出后台核心
  status                        当前核心 PID、预设、连接状态和配置目录
  list                          列出 8 个预设
  load 2                        手动调用矩阵预设并关闭自动上混
  save 2 名称                   保存全部八页，名称可省略
  get A3                        查看该页非零路由
  get A3 5 1                    查询 A3 的 IN 5 → OUT 1
  set A3 5 1 80 A3 6 2 80       一次提交多格，每组为 BUS IN OUT 百分比
  reset A3                      只恢复该页的一对一直通
  clear A3                      清空该页，所有输出静音
  import 文件.xml               加载配置文件
  export 文件.xml               导出全部八页
  undo                          撤销上一次路由编辑（需要后台核心）
  connect / disconnect          接通或断开音频，connect 可启动核心

BUS 为 A1–A5 或 B1–B3，通道为 1–8，百分比为 0–100。
无须打开 GUI。核心未运行时可离线编辑。connected 为 true 时才会改变音频。
命令输出 UTF-8 JSON，退出码 0 成功，2 参数错误，1 执行失败。";
    internal static string Error(string message,int code){
        return new JavaScriptSerializer().Serialize(new {ok=false,code=code,error=message});
    }
    static void WriteFrame(Stream s,string payload){
        byte[] bytes=Encoding.UTF8.GetBytes(payload);
        if(bytes.Length>65536)throw new IOException("命令或结果过长");
        byte[] frame=new byte[bytes.Length+4];
        Buffer.BlockCopy(BitConverter.GetBytes(bytes.Length),0,frame,0,4);
        Buffer.BlockCopy(bytes,0,frame,4,bytes.Length);
        if(!s.WriteAsync(frame,0,frame.Length).Wait(5000))throw new TimeoutException("写入超时");
    }
    static byte[] ReadBytes(Stream s,int size){
        if(size<1||size>65536)throw new IOException("请求大小无效");
        var bytes=new byte[size];int pos=0;
        var sw=Stopwatch.StartNew();
        while(pos<size){
            var t=s.ReadAsync(bytes,pos,size-pos);
            if(!t.Wait(Math.Max(0,6000-(int)sw.ElapsedMilliseconds)))throw new TimeoutException("响应超时，请用 status 或 get 检查结果");
            if(t.Result==0)throw new EndOfStreamException("后台核心已关闭");
            pos+=t.Result;
        }
        return bytes;
    }
    static string ReadFrame(Stream s){
        return Encoding.UTF8.GetString(ReadBytes(s,BitConverter.ToInt32(ReadBytes(s,4),0)));
    }
    internal static bool Own(Mutex m,int timeout){
        try{return m.WaitOne(timeout);}catch(AbandonedMutexException){return true;}
    }
    internal static void Serve(){
        var security=new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(User,PipeAccessRights.FullControl,AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
        Session session=null;
        try{
            var startup=Stopwatch.StartNew();
            while(session==null||!session.exiting){
                using(var stream=new NamedPipeServerStream(Pipe,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,8192,8192,security)){
                    try{
                        var pending=stream.WaitForConnectionAsync();
                        while(!pending.Wait(session==null?300:session.PollMs)){
                            if(session!=null)session.CheckAudio();
                            else if(startup.ElapsedMilliseconds>12000)return;
                        }
                        var args=new JavaScriptSerializer().Deserialize<string[]>(ReadFrame(stream));
                        bool initial=session==null;
                        if(initial)session=new Session();
                        var reply=session.HandleCommand(args,true);
                        WriteFrame(stream,reply);
                        if(initial&&reply.StartsWith("{\"ok\":false",StringComparison.Ordinal))return;
                    }catch(Exception e){
                        try{if(stream.IsConnected)WriteFrame(stream,Error(e.GetBaseException().Message,1));}catch(IOException){}
                        if(session==null)return;
                    }
                }
            }
        }finally{if(session!=null)session.Dispose();}
    }
    static void Launch(){
#if CLI_TEST
        string file="TestCore.exe";
#else
        string file="MatrixCore.exe";
#endif
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,file);
        if(!File.Exists(path))throw new FileNotFoundException("找不到同目录的 "+file);
        // Shell launch keeps the resident core from inheriting the calling script's stdout pipe.
        using(var p=Process.Start(new ProcessStartInfo(path,"--serve"){
            UseShellExecute=true,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory
        })){if(p==null)throw new IOException("不能启动核心");}
    }
    internal static string Send(string[] args,bool polling=false){
        string cmd=args[0].ToLowerInvariant();
        bool startup=cmd=="connect"||cmd=="start";
        if(startup&&args.Length!=1&&!(cmd=="start"&&args.Length==2&&(args[1]=="--offline"||args[1]=="--login")))
            return Error("start [--offline] 或 connect",2);
        using(var guard=new Mutex(false,Gate+".Commands")){
            if(!Own(guard,polling?0:10000)){
                if(polling)return null;
                throw new TimeoutException("其他命令正在运行");
            }
            try{
                using(var main=new Mutex(false,Gate)){
                    bool free=Own(main,0);
                    if(free){
                        try{
                            if(!startup){
                                if(polling)return "";
                                using(var session=new Session())return session.HandleCommand(args,false);
                            }
                        }finally{main.ReleaseMutex();}
                        Launch();
                    }
                    string result;
                    using(var stream=new NamedPipeClientStream(".",Pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)){
                        try{stream.Connect(free?4500:polling?120:1200);}
                        catch(TimeoutException){throw new IOException(free?"后台核心启动超时。":"接口未响应。请退出旧版 MatrixMulti / Matrix8x8 Plus 或检查后台核心。");}
                        WriteFrame(stream,new JavaScriptSerializer().Serialize(args));
                        result=ReadFrame(stream);
                    }
                    if(cmd=="stop" || (free&&result.StartsWith("{\"ok\":false",StringComparison.Ordinal))){
                        if(!Own(main,3500))throw new TimeoutException("核心尚未释放，请执行 status 核对。");
                        main.ReleaseMutex();
                    }
                    // An already-running first AutoMix core only paused on load. Finish the
                    // takeover under the same command mutex without restarting live audio.
                    if(cmd=="load"){
                        var json=new JavaScriptSerializer();
                        var reply=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(result);
                        object value;
                        if((bool)reply["ok"]&&reply.TryGetValue("autoMix",out value)&&
                            json.ConvertToType<AutoSettings>(((System.Collections.Generic.Dictionary<string,object>)value)["settings"]).enabled){
                            string off=Send(new[]{"auto","off"});
                            var after=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(off);
                            if(!(bool)after["ok"])return off;
                            reply["autoMix"]=after["autoMix"];
                            result=json.Serialize(reply);
                        }
                    }
                    return result;
                }
            }finally{guard.ReleaseMutex();}
        }
    }
    [STAThread] public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            if(args.Length==0||args[0]=="--help"||args[0]=="help"||args[0]=="-h"){
                Console.WriteLine(Help);return 0;
            }
            if(args.Length==2&&(args[0].Equals("import",StringComparison.OrdinalIgnoreCase)||args[0].Equals("export",StringComparison.OrdinalIgnoreCase)))
                args[1]=Path.GetFullPath(args[1]);
            string reply=args[0]=="startup"?Login.Handle(args):Send(args);
            var result=new JavaScriptSerializer().DeserializeObject(reply) as System.Collections.Generic.Dictionary<string,object>;
            Console.WriteLine(reply);
            return (bool)result["ok"]?0:(int)result["code"];
        }catch(Exception e){Console.WriteLine(Error(e.GetBaseException().Message,1));return 1;}
    }
}
