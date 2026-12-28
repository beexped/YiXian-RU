using System.Security.Cryptography;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;

sealed class Lang {
    public static readonly UTF8Encoding Utf8=new(false,true);
    static readonly Dictionary<Guid,string> book=Load();
    static Dictionary<Guid,string> Load(){
        using Stream input=Assembly.GetExecutingAssembly().GetManifestResourceStream("YiXianRU.ru.gz") ?? throw new Exception("Словарь не найден.");
        using var zipped=new GZipStream(input,CompressionMode.Decompress);
        using var r=new BinaryReader(zipped,Utf8);
        var map=new Dictionary<Guid,string>();
        while(true){
            var hash=r.ReadBytes(16);
            if(hash.Length==0)break;
            map.Add(new Guid(hash),Utf8.GetString(r.ReadBytes(r.ReadInt32())));
        }
        return map;
    }
    static string Latin(string t){
        const string src="абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
        var conv="a b v g d e yo zh z i y k l m n o p r s t u f kh ts ch sh shch ' y ' e yu ya".Split(' ');
        var sb=new StringBuilder(t.Length);
        foreach(var c in t){
            int n=src.IndexOf(char.ToLowerInvariant(c));
            if(n<0)sb.Append(c switch{'—' or '–'=>'-', '«' or '»'=>'"', '…'=>'.', _=>c});
            else if(char.IsUpper(c))sb.Append(char.ToUpperInvariant(conv[n][0])).Append(conv[n].Substring(1));
            else sb.Append(conv[n]);
        }
        return sb.ToString();
    }
    static readonly Regex special=new(@"\\n|\t|\r|\{[^{}\n]+\}|</?[A-Za-z#][^<>\n]{0,170}>|\[|\]|\r|\n|%[sdif]",RegexOptions.CultureInvariant);
    static bool Compatible(string s,string t) =>
        special.Matches(s).Select(m=>m.Value).SequenceEqual(special.Matches(t).Select(m=>m.Value));
    public int Rows,Translated,Cards,CardDone,Names,NamesDone;
    public List<string> Unknown=new();
    public string Summary=>$"Переведено {Translated:N0} из {Rows:N0} строк. Из них описаний карт — {CardDone} из {Cards}, названий — {NamesDone} из {Names}.";
    public static bool Possible(byte[] head){
        if(head.Length<60)return false;
        int n=BitConverter.ToInt32(head,28);
        return (n>=4 && n<=36 && head.Length>=32+n && (Encoding.ASCII.GetString(head,32,n) is "Localization" or "I2Languages" or "I2Localization"));
    }
    public byte[] Process(byte[] data,bool latin=false,bool verifyOnly=false) {
        using var read=new BinaryReader(new MemoryStream(data,false),Utf8);
        using var output=new MemoryStream(data.Length*2);
        using var write=new BinaryWriter(output,Utf8);
        int Pos()=>(int)read.BaseStream.Position;
        void Require(bool ok){if(!ok)throw new InvalidDataException("Формат локализации не совпадает. Запись отменена.");}
        int Count(int max){int n=read.ReadInt32();Require(n>=0 && n<=max);return n;}
        string Str(){
            int n=Count(2_000_000); int p=Pos();
            Require(p+((n+3)&~3)<=data.Length);
            read.BaseStream.Position+=((n+3)&~3);
            return Utf8.GetString(data,p,n);
        }
        if(!Possible(data))throw new InvalidDataException("Ожидался файл локализации I2.");
        read.BaseStream.Position=28;Str();read.BaseStream.Position+=12;
        Rows=Count(300000); Require(Rows>=5000);
        int start=0,langs=0,englishCheck=0;
        for(int i=0;i<Rows;i++) {
            var key=Str();
            int type=read.ReadInt32();
            int n=Count(32);
            Require(n>=2);
            if(i==0)langs=n;
            Require(langs==n);
            Str(); int from=Pos(); string en=Str();int after=Pos();
            for(int j=2;j<n;j++)Str();
            int flags=Count(64);read.BaseStream.Position+=((flags+3)&~3);
            int touches=Count(64);for(int j=0;j<touches;j++)Str();
            bool card=key.StartsWith("CardDesc_",StringComparison.Ordinal);
            bool name=key.StartsWith("CardName_",StringComparison.Ordinal);
            if(card)Cards++;
            if(name)Names++;
            if(verifyOnly || type!=0 || en.Length==0)continue;
            if(en.Any(c=>c is >= 'a' and <= 'z'))englishCheck++;
            var hash=new Guid(SHA256.HashData(Utf8.GetBytes(en)).AsSpan(0,16));
            if(!book.TryGetValue(hash,out var ru) || !Compatible(en,ru)){
                if(en.Any(c=>char.IsAsciiLetter(c)))Unknown.Add(key.Replace("\t"," ")+"\t"+en.Replace("\t"," ").Replace("\n","\\n").Replace("\r","\\r"));
                continue;
            }
            if(latin)ru=Latin(ru);
            byte[] line=Utf8.GetBytes(ru);
            write.Write(data,start,from-start);
            write.Write(line.Length);write.Write(line);
            while((output.Position&3)!=0)write.Write((byte)0);
            start=after; Translated++;
            if(card)CardDone++;
            if(name)NamesDone++;
        }
        Require(Cards>200 && Names>200);
        bool hasEnglish=data.AsSpan(Pos()).IndexOf("zh-CN\0\0\0\0\0\0\0\u0007\0\0\0English\0\u0002\0\0\0en\0\0"u8)>=0;
        Require(hasEnglish);
        if(verifyOnly)return data;
        Require(englishCheck>1000 && Translated>=2000 && CardDone*2>=Cards && NamesDone*2>=Names);
        write.Write(data,start,data.Length-start);
        byte[] result=output.ToArray();
        new Lang().Process(result,verifyOnly:true);
        return result;
    }
}
