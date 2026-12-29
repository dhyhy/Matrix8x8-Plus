using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Web.Script.Serialization;

// Invoked on the GUI thread, or on the single offline owner of Current.xml.
sealed partial class Desk {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static void Require(bool ok,string message){
        if(!ok)throw new ArgumentException(message);
    }
    static int Channel(string s){
        int i;
        Require(int.TryParse(s,NumberStyles.None,Inv,out i)&&i>=1&&i<=8,"通道号或槽位应为 1–8");
        return i-1;
    }
    static int Tab(string s){
        int i=Array.IndexOf(Patch.buses,s.ToUpperInvariant());
        Require(i>=0,"BUS 应为 A1–A5 或 B1–B3");return i;
    }
    static string PresetName(string s){
        s=s.Trim();
        Require(s.Length>=1&&s.Length<=24&&!s.Any(char.IsControl),"预设名应为 1–24 个可见字符");
        return s;
    }
    int FindPreset(string key){
        int numeric;
        if(int.TryParse(key,NumberStyles.None,Inv,out numeric))return Channel(key);
        int[] found=Enumerable.Range(0,8).Where(i=>slots[i]!=null&&String.Equals(key,slots[i].name,StringComparison.OrdinalIgnoreCase)).ToArray();
        Require(found.Length>0,"没有名为 "+key+" 的预设");
        Require(found.Length==1,"同名预设不止一个，请指定槽位号");return found[0];
    }
    void CommitCommand(Patch next,int active=-1,bool isUndo=false){
        // Validate and save the entire candidate before publishing a single audio update.
        next.Save(Patch.Slot(-1));
        if(isUndo)undo.Pop();else Push();
        p=next;
        if(active>=0)slots[active]=p.Copy();
        Change();saveAt=0;
        if(active>=0)selected=active;
        Note(active>=0?"CLI 已调用预设 "+(active+1)+"  ·  "+p.name:"CLI 已更新路由    "+bus[p.page]);
    }
    object RunCommand(string[] a,bool running){
        Require(a!=null&&a.Length>0&&!a.Any(s=>s==null),"缺少命令");
        if(running&&!Enabled)throw new InvalidOperationException("请先关闭矩阵中的编辑对话框");
        string cmd=a[0].ToLowerInvariant();
        object data=null;
        switch(cmd){
            case "status":
                Require(a.Length==1,"status");data=new {directory=Patch.Dir};break;
            case "list":
                Require(a.Length==1,"list");
                data=slots.Select((q,i)=>new {slot=i+1,name=q==null?null:q.name,active=i==selected}).ToArray();break;
            case "get":{
                Require(a.Length==2||a.Length==4,"get BUS [IN OUT]");
                int b=Tab(a[1]);int r=-1,c=-1;
                if(a.Length==4){c=Channel(a[2]);r=Channel(a[3]);}
                var cells=new List<object>();
                for(int j=0;j<8;j++)for(int k=0;k<8;k++){
                    var val=p.g[Patch.Id(b,j,k)];
                    if(r<0?val!=0:r==j&&c==k)cells.Add(new {bus=bus[b],input=k+1,output=j+1,percent=Math.Round(val*100.0,5)});
                }
                data=cells;break;
            }
            case "set":{
                Require(a.Length>1&&(a.Length-1)%4==0,"set BUS IN OUT 百分比 [BUS IN OUT 百分比 ...]");
                Patch next=p.Copy();
                for(int i=1;i<a.Length;i+=4){
                    int b=Tab(a[i]),c=Channel(a[i+1]),r=Channel(a[i+2]);
                    float gain;
                    Require(float.TryParse(a[i+3],NumberStyles.AllowDecimalPoint,Inv,out gain)&&gain>=0&&gain<=100,"增益应为 0–100 的数字，例如 12.5");
                    next.g[Patch.Id(b,r,c)]=gain/100f;next.page=b;
                }
                CommitCommand(next);data=new {changes=(a.Length-1)/4};break;
            }
            case "reset":case "clear":{
                Require(a.Length==2,cmd+" BUS");
                Patch next=p.Copy();int b=Tab(a[1]);next.page=b;
                if(cmd=="reset")next.Reset(b);else Array.Clear(next.g,b*64,64);
                CommitCommand(next);break;
            }
            case "load":{
                Require(a.Length==2,"load 槽位或名称");int i=FindPreset(a[1]);
                Require(File.Exists(Patch.Slot(i)),"该预设槽位为空");
                CommitCommand(Patch.Read(Patch.Slot(i)),i);data=new {name=p.name};break;
            }
            case "save":{
                Require(a.Length==2||a.Length==3,"save 槽位 [名称]");int i=Channel(a[1]);
                string name=a.Length==3?PresetName(a[2]):null;
                if(saveAt!=0){p.Save(Patch.Slot(-1));saveAt=0;}
                Store(i,name);data=new {name=slots[i].name};break;
            }
            case "import":
                Require(a.Length==2,"import 路径.xml");CommitCommand(Patch.Read(a[1],p));break;
            case "export":{
                Require(a.Length==2,"export 路径.xml");
                string path=Path.GetFullPath(a[1]);
                Require(String.Equals(Path.GetExtension(path),".xml",StringComparison.OrdinalIgnoreCase),"导出文件必须为 .xml");
                Require(!Enumerable.Range(-1,9).Any(i=>String.Equals(path,Patch.Slot(i),StringComparison.OrdinalIgnoreCase)),"请选择独立的导出文件，槽位请用 save");
                p.Save(path);data=new {file=path};break;
            }
            case "undo":
                Require(a.Length==1&&running&&undo.Count>0,"当前窗口没有可以撤销的操作");
                CommitCommand(undo.Peek(),-1,true);break;
            case "connect":case "disconnect":
                Require(a.Length==1&&running,"请先打开新版 MatrixMulti.exe，再执行 "+cmd);
                if(cmd=="connect"&&!live){ToggleAudio();if(!live)throw new InvalidOperationException(note);}
                if(cmd=="disconnect"&&live)ToggleAudio();break;
            default:throw new ArgumentException("未知命令。请运行 MatrixCLI.exe --help");
        }
        return new {ok=true,command=cmd,running=running,connected=live,tab=bus[p.page],preset=selected<0?(int?)null:selected+1,data=data};
    }
    internal string HandleCommand(string[] args,bool running){
        try{return new JavaScriptSerializer().Serialize(RunCommand(args,running));}
        catch(Exception e){return Cli.Error(e.Message,e is ArgumentException?2:1);}
    }
}
