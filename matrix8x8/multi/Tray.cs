using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;

sealed partial class Desk {
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    EventWaitHandle wake;
    bool exitView,initiallyHidden,waitingForAudio;
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    static Icon GridIcon(){
        using(var b=new Bitmap(32,32)){
            using(var g=Graphics.FromImage(b)){
                g.Clear(bg);
                using(var bright=new SolidBrush(mint))
                using(var muted=new SolidBrush(C(0x476276))){
                    for(int r=0;r<3;r++)for(int c=0;c<3;c++)
                        g.FillRectangle(r+c==2||r+c==1?bright:muted,3+c*9,3+r*9,7,7);
                }
            }
            var h=b.GetHicon();
            try{using(var icon=Icon.FromHandle(h))return (Icon)icon.Clone();}
            finally{DestroyIcon(h);}
        }
    }
    protected override void SetVisibleCore(bool show){
        if(initiallyHidden&&show){
            initiallyHidden=false;
            if(!IsHandleCreated)CreateHandle();
            show=false;
        }
        base.SetVisibleCore(show);
    }
    void RestoreView(){
        if(!Enabled){if(autoWindow!=null)autoWindow.Activate();return;}
        Show();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();
    }
    void TrayAction(Action action){
        if(!Enabled)return;
        try{action();}
        catch(Exception e){tray.ShowBalloonTip(4000,"Matrix8x8 Plus",e.Message,ToolTipIcon.Warning);}
    }
    void ToggleAuto(){
        Sync(false);
        Apply("auto",auto.settings.enabled?"off":"on");
        Note(auto.settings.enabled?"自动上混已开启，点击右侧箭头可调整参数。":"自动上混已关闭。");
    }
    void ExitView(bool stop){
        if(stop)Request("stop");
        exitView=true;
        Close();
    }
    string TrayState(){
        return live?"已连接":waitingForAudio?"等待音频":"未连接";
    }
    void InitTray(bool hide){
        initiallyHidden=hide;
        wake=new EventWaitHandle(false,EventResetMode.AutoReset,Cli.Gate+".Show");
        trayMenu=new ContextMenuStrip();
        var open=trayMenu.Items.Add("打开主窗口",null,(s,e)=>RestoreView());
        trayMenu.Items.Add(new ToolStripSeparator());
        var audio=trayMenu.Items.Add("连接音频",null,(s,e)=>TrayAction(ToggleAudio));
        var mix=new ToolStripMenuItem("自动上混",null,(s,e)=>TrayAction(ToggleAuto));
        trayMenu.Items.Add(mix);
        var boot=new ToolStripMenuItem("开机启动");
        var labels=new[]{"关闭","显示主窗口","只显示托盘图标","仅运行核心（无界面、无托盘）"};
        for(int i=0;i<labels.Length;i++){
            string mode=Login.Modes[i];
            boot.DropDownItems.Add(labels[i],null,(s,e)=>TrayAction(()=>Login.Set(mode)));
        }
        trayMenu.Items.Add(boot);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("退出界面，保留音频核心",null,(s,e)=>TrayAction(()=>ExitView(false)));
        trayMenu.Items.Add("退出并停止音频核心",null,(s,e)=>TrayAction(()=>ExitView(true)));
        trayMenu.Opening+=(s,e)=>{
            if(!Enabled){e.Cancel=true;return;}
            Safe(()=>Sync(true));
            audio.Text=live?"断开音频":waitingForAudio?"取消等待连接":"连接音频";
            mix.Checked=auto.settings.enabled;
            mix.Text="自动上混    "+AutoLabel();
            string selectedMode="other";
            Safe(()=>selectedMode=Login.Read());
            for(int i=0;i<labels.Length;i++)
                ((ToolStripMenuItem)boot.DropDownItems[i]).Checked=Login.Modes[i]==selectedMode;
            boot.Text=selectedMode=="other"?"开机启动（其他目录）":"开机启动";
        };
        tray=new NotifyIcon{Icon=Icon,ContextMenuStrip=trayMenu,Text="Matrix8x8 Plus"};
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)RestoreView();};
#if !CLI_TEST
        tray.Visible=true;
#endif
        FormClosing+=(s,e)=>{
            if(!exitView&&e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;Hide();
            }
        };
        FormClosed+=(s,e)=>{
            tray.Visible=false;tray.Dispose();trayMenu.Dispose();wake.Dispose();
        };
    }
    void RefreshTray(){
        if(tray==null)return;
        if(wake.WaitOne(0))RestoreView();
        string text="Matrix8x8 Plus  ·  "+TrayState()+"  ·  上混 "+AutoLabel();
        if(tray.Text!=text)tray.Text=text;
#if CLI_TEST
        File.WriteAllText(Path.Combine(Patch.Dir,"tray-state.txt"),Visible?"window":"tray");
        string hide=Path.Combine(Patch.Dir,"hide-view");
        if(File.Exists(hide)){File.Delete(hide);Close();}
#endif
    }
}
