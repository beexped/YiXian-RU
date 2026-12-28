using AssetsTools.NET;
using AssetsTools.NET.Extra;
using System.Security.Cryptography;
using System.Text;

sealed class Archive : IDisposable{
    readonly AssetsManager am=new();
    public BundleFileInstance B;
    public AssetsFile? FileInBundle;
    public AssetFileInfo? Info;
    public int Index;
    public byte[]? Table;
    public Archive(string path){
        using(var check=File.OpenRead(path)){
            var head=new byte[8];check.ReadExactly(head);
            if(!head.AsSpan().SequenceEqual("UnityFS\0"u8))throw new InvalidDataException("Это не архив UnityFS.");
        }
        var source=File.OpenRead(path);
        try {
            B=am.LoadBundleFile(source,true);
            var ds=B.file.BlockAndDirInfo.DirectoryInfos;
            for(int i=0;i<ds.Count;i++) {
                if(ds[i].DecompressedSize<1_000_000 || !B.file.IsAssetsFile(i))continue;
                var file=am.LoadAssetsFileFromBundle(B,i,false).file;
                foreach(var obj in file.GetAssetsOfType(114)){
                    if(obj.ByteSize<1_000_000 || obj.ByteSize>96_000_000)continue;
                    var r=file.Reader;
                    r.Position=obj.GetAbsoluteByteOffset(file);
                    if(!Lang.Possible(r.ReadBytes(80)))continue;
                    if(Info!=null)throw new InvalidDataException("В архиве две таблицы I2.");
                    Index=i;FileInBundle=file;Info=obj;
                    r.Position=obj.GetAbsoluteByteOffset(file);
                    Table=r.ReadBytes((int)obj.ByteSize);
                    if(Table.Length!=obj.ByteSize)throw new InvalidDataException("Неполный ресурс.");
                }
            }
        }catch{source.Dispose();am.UnloadAll();throw;}
    }
    public void Dispose()=>am.UnloadAll();
    public void Create(string dest,byte[] newTable){
        if(Info==null || FileInBundle==null)throw new InvalidDataException();
        Info.SetNewData(newTable);
        B.file.BlockAndDirInfo.DirectoryInfos[Index].SetNewData(FileInBundle);
        using var plain=new MemoryStream();
        B.file.Write(new AssetsFileWriter(plain));
        plain.Position=0;
        var unpacked=new AssetBundleFile();
        unpacked.Read(new AssetsFileReader(plain));
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            unpacked.Pack(new AssetsFileWriter(f),AssetBundleCompressionType.LZ4);
            f.Flush(true);
        }
        using var verify=new Archive(dest);
        if(verify.Table==null || !newTable.AsSpan().SequenceEqual(verify.Table) || verify.Info!.PathId!=Info.PathId
            || !B.file.GetAllFileNames().SequenceEqual(verify.B.file.GetAllFileNames()))
            throw new InvalidDataException("Контрольное чтение русского архива не прошло.");
        var copy=verify.FileInBundle!;
        if(FileInBundle.Metadata.AssetInfos.Count!=copy.Metadata.AssetInfos.Count)throw new InvalidDataException("Изменился состав архива.");
        foreach(var a in FileInBundle.Metadata.AssetInfos){
            if(a.PathId==Info.PathId)continue;
            var b=copy.GetAssetInfo(a.PathId);
            if(b==null || b.ByteSize!=a.ByteSize || a.TypeId!=b.TypeId)throw new InvalidDataException("Изменён посторонний объект.");
            FileInBundle.Reader.Position=a.GetAbsoluteByteOffset(FileInBundle);
            copy.Reader.Position=b.GetAbsoluteByteOffset(copy);
            int remain=(int)a.ByteSize;
            while(remain>0) {
                int n=Math.Min(remain,131072);
                if(!FileInBundle.Reader.ReadBytes(n).AsSpan().SequenceEqual(copy.Reader.ReadBytes(n)))throw new InvalidDataException("Изменены посторонние данные.");
                remain-=n;
            }
        }
    }
}
