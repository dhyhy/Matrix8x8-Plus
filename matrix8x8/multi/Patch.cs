using System;
using System.IO;
using System.Xml.Linq;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;

static class Audio {
    const string Dll="MatrixAudio.dll";
    [DllImport(Dll)] internal static extern void SetPatch([In] float[] g);
    [DllImport(Dll)] internal static extern int Connect();
    [DllImport(Dll)] internal static extern void Disconnect();
    [DllImport(Dll)] internal static extern int State();
    [DllImport(Dll)] internal static extern int Blocks();
    [DllImport(Dll)] internal static extern int InputMask(int strip,float threshold);
    [DllImport(Dll)] internal static extern void SetBass(int hz,float amount);
}

sealed class Patch {
    public float[] g=new float[512];
    public int page=0;
    public string name="未命名";
    public static string[] buses={"A1","A2","A3","A4","A5","B1","B2","B3"};
    public static int Id(int tab,int row,int col){return tab*64+row*8+col;}
    public int Index(int r,int c){return Id(page,r,c);}
    public Patch(){for(int i=0;i<8;i++)Reset(i);}
    public Patch Copy(){var p=(Patch)MemberwiseClone();p.g=(float[])g.Clone();return p;}
    public bool Same(Patch p){return p!=null && g.SequenceEqual(p.g);}
    public void Reset(int d){
        Array.Clear(g,d*64,64);
        for(int i=0;i<8;i++)g[Id(d,i,i)]=1;
    }
    public double PeakSum(int row){
        double sum=0;for(int col=0;col<8;col++)sum+=g[Index(row,col)];return sum;
    }
    public static string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Matrix8x8-Multi");
    public static string Legacy=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Voicemeeter","Matrix8x8Config.xml");
    public static string Slot(int n){return Path.Combine(Dir,n<0?"Current.xml":"Preset-"+(n+1)+".xml");}
    public void Save(string path){
        var x=new XElement("MatrixMulti",new XAttribute("version",2),new XAttribute("name",name),new XAttribute("tab",page));
        for(int b=0;b<8;b++){
            var tab=new XElement("bus",new XAttribute("id",buses[b]));
            for(int i=0;i<64;i++)if(g[b*64+i]!=0)
                tab.Add(new XElement("route",new XAttribute("out",i/8+1),new XAttribute("in",i%8+1),new XAttribute("gain",g[b*64+i])));
            x.Add(tab);
        }
        path=Path.GetFullPath(path);
        if(String.Equals(path,Legacy,StringComparison.OrdinalIgnoreCase))throw new IOException("请另存为新文件，保留原版配置。");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            x.Save(temp);
            if(File.Exists(path))File.Replace(temp,path,path+".bak");else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static int ReadInt(XElement x,string key,int max){
        int v=(int)x.Attribute(key); if(v<0||v>max)throw new InvalidDataException(key);return v;
    }
    static float Gain(XAttribute a){
        float g=(float)a;if(!(g>=0&&g<=1))throw new InvalidDataException("增益应在 0 至 100% 之间");return g;
    }
    public static Patch Read(string path,Patch baseline=null){
        if(new FileInfo(path).Length>2000000)throw new InvalidDataException("配置文件过大");
        XElement x;
        // The shipping Matrix 8 v1.0.1.1 writes a self-closing header AND a closing tag.
        string raw=File.ReadAllText(path);
        if(raw.Contains("<VBAudioVoicemeeterMatrix8x8>") &&
           System.Text.RegularExpressions.Regex.IsMatch(raw,@"<Matrix8x8Configuration\s[^>]*?/>"))
            raw=raw.Replace("</Matrix8x8Configuration>","");
        using(var reader=System.Xml.XmlReader.Create(new StringReader(raw),new System.Xml.XmlReaderSettings{DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null}))
            x=XElement.Load(reader);
        var p=new Patch();
        if(x.Name=="VBAudioVoicemeeterMatrix8x8"){
            if(baseline!=null)p=baseline.Copy();
            p.name="原版路由";p.page=ReadInt(x.Element("Matrix8x8Configuration"),"nBus",7);
            p.Reset(p.page);
            var seen=0;
            foreach(var row in x.Descendants("Matrix8x8")){
                int r=ReadInt(row,"nOut",8)-1;
                if(r<0||(seen&(1<<r))!=0)throw new InvalidDataException("输出行缺失或重复");
                seen|=1<<r;
                for(int c=0;c<8;c++)p.g[p.Index(r,c)]=Gain(row.Attribute("g"+(c+1)));
            }
            if(seen!=255)throw new InvalidDataException("原版矩阵应有 8 行");
        }else if(x.Name=="MatrixMulti"&&(int)x.Attribute("version")==2){
            p.name=(string)x.Attribute("name")??"未命名";p.page=ReadInt(x,"tab",7);
            Array.Clear(p.g,0,512);
            int tabs=0;
            foreach(var tab in x.Elements("bus")){
                int b=Array.IndexOf(buses,(string)tab.Attribute("id"));
                if(b<0||(tabs&(1<<b))!=0)throw new InvalidDataException("标签页名称错误或重复");
                tabs|=1<<b;
                foreach(var e in tab.Elements("route")){
                    int r=ReadInt(e,"out",8)-1,c=ReadInt(e,"in",8)-1;
                    if(r<0||c<0)throw new InvalidDataException("通道号应为 1–8");
                    p.g[Id(b,r,c)]=Gain(e.Attribute("gain"));
                }
            }
            if(tabs!=255)throw new InvalidDataException("配置不完整，需要 8 个标签页");
        }else throw new InvalidDataException("请选择 Matrix Multi 或原版 Matrix 8 配置");
        return p;
    }
}
