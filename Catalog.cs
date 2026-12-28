using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Unity Addressables, compact JSON catalog. Only a record for the exact local bundle may be changed.
static class Catalog {
    static uint Crc(string path) {
        using var a=new Archive(path);
        var r=a.B.file.DataReader;
        var count=a.B.file.BlockAndDirInfo.BlockInfos.Sum(b=>(long)b.DecompressedSize);
        r.Position=0;
        var lookup=new uint[256];
        for(uint i=0;i<256;i++){
            uint v=i;
            for(int j=0;j<8;j++)v=(v&1)!=0 ? (v>>1)^0xedb88320u : v>>1;
            lookup[i]=v;
        }
        uint state=uint.MaxValue;
        while(count>0){
            int n=(int)Math.Min(count,65536);
            var b=r.ReadBytes(n);
            if(b.Length!=n)throw new EndOfStreamException();
            foreach(byte x in b)state=lookup[(state^x)&255]^(state>>8);
            count-=n;
        }
        return ~state;
    }
    public static byte[]? Update(string file,string oldBundle,string newBundle) {
        if(!File.Exists(file))return null;
        var json=File.ReadAllText(file);
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        if(!root.TryGetProperty("m_InternalIds",out var ids) || !root.TryGetProperty("m_EntryDataString",out var e) || !root.TryGetProperty("m_ExtraDataString",out var d))
            return null;
        string name=Path.GetFileName(oldBundle);
        var wanted=ids.EnumerateArray().Select((x,i)=>(s:x.GetString(),i)).Where(x=>x.s?.EndsWith(name,StringComparison.OrdinalIgnoreCase)==true).Select(x=>x.i).ToHashSet();
        if(wanted.Count==0)return null;
        byte[] entries=e.GetBytesFromBase64(),data=d.GetBytesFromBase64();
        int n=BitConverter.ToInt32(entries);
        if(n<1 || entries.Length!=4+28L*n)throw new Exception("Неизвестный формат каталога Unity.");
        using var more=new MemoryStream(); more.Write(data);
        for(int p=4;p<entries.Length;p+=28){
            if(!wanted.Contains(BitConverter.ToInt32(entries,p)))continue;
            int id=BitConverter.ToInt32(entries,p+16);
            if(id<0)continue;
            if(data[id]!=7)throw new Exception("Неизвестные параметры загрузки перевода.");
            int off=id+1;off+=1+data[off];off+=1+data[off];
            int len=BitConverter.ToInt32(data,off);
            var src=Encoding.Unicode.GetString(data,off+4,len);
            using var field=JsonDocument.Parse(src);
            if(!field.RootElement.TryGetProperty("m_Crc",out var crc) || crc.GetUInt32()==0)continue;
            uint prior=Crc(oldBundle);
            if(prior!=crc.GetUInt32())throw new Exception("Содержимое языкового архива не соответствует каталогу. Проверьте файлы игры в Steam.");
            uint next=Crc(newBundle);
            if(next==0)throw new InvalidDataException("Проверка CRC не пройдена.");
            var text=Regex.Replace(src,"(\"m_Crc\"\\s*:\\s*)[0-9]+",m=>m.Groups[1].Value+next);
            text=Regex.Replace(text,"(\"m_BundleSize\"\\s*:\\s*)[0-9]+",m=>m.Groups[1].Value+new FileInfo(newBundle).Length);
            using var check=JsonDocument.Parse(text);
            if(check.RootElement.GetProperty("m_Crc").GetUInt32()!=next)throw new InvalidDataException("Проверка метаданных не пройдена.");
            BitConverter.GetBytes(checked((int)more.Position)).CopyTo(entries,p+16);
            byte[] updated=Encoding.Unicode.GetBytes(text);
            more.Write(data,id,off-id);more.Write(BitConverter.GetBytes(updated.Length));more.Write(updated);
        }
        if(more.Length==data.Length)return null;
        var output=json.Replace(e.GetRawText(),"\""+Convert.ToBase64String(entries)+"\"").Replace(d.GetRawText(),"\""+Convert.ToBase64String(more.ToArray())+"\"");
        using var test=JsonDocument.Parse(output);
        if(!entries.AsSpan().SequenceEqual(test.RootElement.GetProperty("m_EntryDataString").GetBytesFromBase64())||
           !more.ToArray().AsSpan().SequenceEqual(test.RootElement.GetProperty("m_ExtraDataString").GetBytesFromBase64()))throw new InvalidDataException("Ошибка пересборки каталога.");
        return Lang.Utf8.GetBytes(output);
    }
}
