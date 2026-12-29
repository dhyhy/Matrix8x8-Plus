using System;
using System.IO;
using Microsoft.Win32;
using System.Web.Script.Serialization;

static class Login {
    internal static readonly string[] Modes={"off","window","tray","core"};
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run",Name="Matrix8x8Plus";
    static string Command(string mode){
        if(Array.IndexOf(Modes,mode)<0)throw new ArgumentException("startup status | off | window | tray | core");
        if(mode=="off")return "";
        string file=mode=="core"?"MatrixCore.exe":"Matrix8x8Plus.exe";
#if CLI_TEST
        file=mode=="core"?"TestCore.exe":"TestDesk.exe";
#endif
        return "\""+Path.Combine(AppDomain.CurrentDomain.BaseDirectory,file)+"\" --login "+mode;
    }
    internal static string Read(){
        string cmd;
#if CLI_TEST
        string file=Path.Combine(Patch.Dir,"startup.txt");
        cmd=File.Exists(file)?File.ReadAllText(file):"";
#else
        using(var key=Registry.CurrentUser.OpenSubKey(Run))
            cmd=key==null?"":(string)key.GetValue(Name,"");
#endif
        foreach(var m in Modes)if(String.Equals(cmd,Command(m),StringComparison.OrdinalIgnoreCase))return m;
        return "other";
    }
    internal static void Set(string mode){
        string cmd=Command(mode);
        if(cmd.Length>260)throw new IOException("启动路径太长，请将程序放在更短的目录下。");
        if(mode!="off"&&!File.Exists(cmd.Split('"')[1]))throw new FileNotFoundException("请先解压完整程序包。");
#if CLI_TEST
        Directory.CreateDirectory(Patch.Dir);
        File.WriteAllText(Path.Combine(Patch.Dir,"startup.txt"),cmd);
#else
        using(var key=Registry.CurrentUser.CreateSubKey(Run)){
            if(mode=="off")key.DeleteValue(Name,false);
            else key.SetValue(Name,cmd,RegistryValueKind.String);
        }
#endif
        if(Read()!=mode)throw new IOException("未能保存登录启动选项。");
    }
    internal static string Handle(string[] args){
        if(args.Length>2)throw new ArgumentException("startup status | off | window | tray | core");
        if(args.Length==2&&args[1]!="status")Set(args[1]);
        string mode=Read();
        return new JavaScriptSerializer().Serialize(new {ok=true,command="startup",data=new {mode,commandLine=mode=="other"?null:Command(mode)}});
    }
}
