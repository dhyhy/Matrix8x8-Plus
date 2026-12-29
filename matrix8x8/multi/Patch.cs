using System;
using System.IO;
using System.Xml.Linq;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;

static class Audio {
    const string Dll="MatrixAudio.dll";
    [DllImport(Dll)] internal static extern void SetPatch([In] float[] g,int enabled);
    [DllImport(Dll)] internal static extern int Connect();
    [DllImport(Dll)] internal static extern void Disconnect();
    [DllImport(Dll)] internal static extern int State();
    [DllImport(Dll)] internal static extern int Blocks();
}

sealed class Patch {
    public float[] g=new float[4096];
    public int mask, dest=2, src=2;
    public string name="未命名";
    public static string[] buses={"A1","A2","A3","A4","A5","B1","B2","B3"};
    public static int Id(int d,int s,int row,int col){return (8*d+row)*64+8*s+col;}
    public int Index(int r,int c){return Id(dest,src,r,c);}
    public bool On(int d){return (mask & (1<<d))!=0;}
    public Patch(){for(int i=0;i<64;i++)g[i*65]=1;}
    public Patch Copy(){var p=(Patch)MemberwiseClone();p.g=(float[])g.Clone();return p;}
    public bool Same(Patch p){return p!=null && p.mask==mask && g.SequenceEqual(p.g);}
    public void Reset(int d){
        Array.Clear(g,d*512,512);
        for(int i=0;i<8;i++)g[Id(d,d,i,i)]=1;
    }
    public double PeakSum(int row){
        double sum=0;for(int s=0;s<64;s++)sum+=g[(dest*8+row)*64+s];return sum;
    }
    public static string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Matrix8x8-Multi");
    public static string Legacy=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Voicemeeter","Matrix8x8Config.xml");
    public static string Slot(int n){return Path.Combine(Dir,n<0?"Current.xml":"Preset-"+(n+1)+".xml");}
    public void Save(string path){
        var x=new XElement("MatrixMulti",new XAttribute("version",1),new XAttribute("name",name),
            new XAttribute("enabled",mask),new XAttribute("dest",dest),new XAttribute("src",src));
        for(int i=0;i<4096;i++)if(g[i]!=0)
            x.Add(new XElement("route",new XAttribute("out",i/64),new XAttribute("in",i%64),new XAttribute("gain",g[i])));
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
            p.name="原版路由";p.dest=p.src=ReadInt(x.Element("Matrix8x8Configuration"),"nBus",7);
            p.mask|=1<<p.dest;p.Reset(p.dest);
            var seen=0;
            foreach(var row in x.Descendants("Matrix8x8")){
                int r=ReadInt(row,"nOut",8)-1;
                if(r<0||(seen&(1<<r))!=0)throw new InvalidDataException("输出行缺失或重复");
                seen|=1<<r;
                for(int c=0;c<8;c++)p.g[p.Index(r,c)]=Gain(row.Attribute("g"+(c+1)));
            }
            if(seen!=255)throw new InvalidDataException("原版矩阵应有 8 行");
        }else if(x.Name=="MatrixMulti"&&(int)x.Attribute("version")==1){
            p.name=(string)x.Attribute("name")??"未命名";p.mask=ReadInt(x,"enabled",255);
            p.dest=ReadInt(x,"dest",7);p.src=ReadInt(x,"src",7);
            Array.Clear(p.g,0,4096);
            foreach(var e in x.Elements("route")){
                int i=ReadInt(e,"out",63)*64+ReadInt(e,"in",63);
                p.g[i]=Gain(e.Attribute("gain"));
            }
        }else throw new InvalidDataException("请选择 Matrix Multi 或原版 Matrix 8 配置");
        return p;
    }
}
