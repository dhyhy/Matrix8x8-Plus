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
    static readonly string Pipe="Matrix8x8.Multi.1."+User.Value+"."+Process.GetCurrentProcess().SessionId;
    static Cli(){
#if CLI_TEST
        var root=Environment.GetEnvironmentVariable("MATRIX_TEST_DIR");
        if(String.IsNullOrEmpty(root))throw new InvalidOperationException("Missing test folder");
        Patch.Dir=root;Patch.Legacy=Path.Combine(root,"legacy.xml");
        string suffix=Path.GetFileName(root);
        Gate+="."+suffix;Pipe+="."+suffix;
#endif
    }
    const string Help=@"MatrixCLI  •  Matrix 8×8 Multi
  status                        当前标签、预设、连接状态和配置目录
  list                          列出 8 个预设
  load 2                        按编号或名称调用完整预设
  save 2 名称                   保存全部八页，名称可省略
  get A3                        查看该页非零路由
  get A3 5 1                    查询 A3 的 IN 5 → OUT 1
  set A3 5 1 80 A3 6 2 80       一次提交多格，每组为 BUS IN OUT 百分比
  reset A3                      只恢复该页的一对一直通
  clear A3                      清空该页，所有输出静音
  import 文件.xml               加载配置文件
  export 文件.xml               导出全部八页
  undo                          撤销上一次路由编辑（需要窗口）
  connect / disconnect          接通或断开音频（需要窗口）

BUS 为 A1–A5 或 B1–B3，通道为 1–8，百分比为 0–100。
窗口关闭时可离线编辑。connected 为 true 时才会改变音频。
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
            if(t.Result==0)throw new EndOfStreamException("矩阵窗口已关闭");
            pos+=t.Result;
        }
        return bytes;
    }
    static string ReadFrame(Stream s){
        return Encoding.UTF8.GetString(ReadBytes(s,BitConverter.ToInt32(ReadBytes(s,4),0)));
    }
    internal static void Listen(Desk desk){
        var security=new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(User,PipeAccessRights.FullControl,AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
        var thread=new Thread(()=>{
            while(!desk.IsDisposed){
                try{
                    using(var stream=new NamedPipeServerStream(Pipe,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,8192,8192,security)){
                        stream.WaitForConnection();
                        var args=new JavaScriptSerializer().Deserialize<string[]>(ReadFrame(stream));
                        var reply=(string)desk.Invoke(new Func<string>(()=>desk.HandleCommand(args,true)));
                        WriteFrame(stream,reply);
                    }
                }catch(Exception ex){Debug.WriteLine(ex);Thread.Sleep(60);}
            }
        });
        thread.Name="Matrix CLI";thread.IsBackground=true;thread.Start();
    }
    static bool Own(Mutex m,int timeout){
        try{return m.WaitOne(timeout);}catch(AbandonedMutexException){return true;}
    }
    static string Send(string[] args){
        using(var guard=new Mutex(false,Gate+".Commands")){
            if(!Own(guard,10000))throw new TimeoutException("其他命令正在运行");
            try{
                using(var main=new Mutex(false,Gate)){
                    if(Own(main,0)){
                        try{
                            using(var desk=new Desk(false,true))return desk.HandleCommand(args,false);
                        }finally{main.ReleaseMutex();}
                    }
                    // Never edit the files underneath another instance, even on IPC failure.
                    using(var stream=new NamedPipeClientStream(".",Pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)){
                        try{stream.Connect(1800);}
                        catch(TimeoutException){throw new IOException("运行中的窗口未响应。若为旧版，请先退出并打开同目录新版 MatrixMulti.exe。");}
                        WriteFrame(stream,new JavaScriptSerializer().Serialize(args));
                        return ReadFrame(stream);
                    }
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
            string reply=Send(args);
            var result=new JavaScriptSerializer().DeserializeObject(reply) as System.Collections.Generic.Dictionary<string,object>;
            Console.WriteLine(reply);
            return (bool)result["ok"]?0:(int)result["code"];
        }catch(Exception e){Console.WriteLine(Error(e.GetBaseException().Message,1));return 1;}
    }
}
