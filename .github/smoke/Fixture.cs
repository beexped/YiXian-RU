using AssetsTools.NET;
using AssetsTools.NET.Extra;
using System.Text;

// A disposable fake game folder for the installer test. It never uses game data.
if (Directory.Exists("fixture")) throw new IOException("Fixture directory already exists.");
using var bytes = new MemoryStream();
using var writer = new BinaryWriter(bytes, Encoding.UTF8, true);
void Field(string text) {
    var payload = Encoding.UTF8.GetBytes(text);
    writer.Write(payload.Length);
    writer.Write(payload);
    while (bytes.Position % 4 != 0) writer.Write((byte)0);
}
writer.Write(new byte[28]);
Field("Localization");
writer.Write(new byte[12]);
writer.Write(6000);
var random = new Random(1948800);
var filler = new byte[96];
for (int i = 0; i < 6000; ++i) {
    Field((i % 2 == 0 ? "CardDesc_" : "CardName_") + i);
    writer.Write(0);
    writer.Write(2);
    random.NextBytes(filler);
    Field(Convert.ToHexString(filler));
    Field(i % 2 == 0 ? "Confirm" : "Back");
    writer.Write(0);
    writer.Write(0);
}
Field("zh-CN");
writer.Write(0);
Field("English");
Field("en");
var dat = bytes.ToArray();

string path="fixture/YiXianPai_Data/StreamingAssets/aa/StandaloneWindows64";
Directory.CreateDirectory(path);
var dest=path+"/0123456789abcdef0123456789abcdef.bundle";
var plain=new MemoryStream();var w=new AssetsFileWriter(plain);var h=new AssetsFileHeader{Version=22,MetadataSize=100,FileSize=4096,DataOffset=4096}; h.Write(w);new AssetsFileMetadata{UnityVersion="2022.3.62f1",TargetPlatform=19,TypeTreeTypes=new(),AssetInfos=new List<AssetFileInfo>(),ScriptTypes=new(),Externals=new(),RefTypes=new(),UserInformation=""}.Write(w,22);plain.SetLength(4096);
plain.Position=0;var assets=new AssetsFile();assets.Read(plain);
var typ=new TypeTreeType{ TypeId=114,ScriptTypeIndex=0, ScriptIdHash=new Hash128(new byte[16]),TypeHash=new Hash128(new byte[16]), TypeDependencies=Array.Empty<int>() };
assets.Metadata.TypeTreeTypes.Add(typ);
assets.Metadata.ScriptTypes.Add(new AssetPPtr(0,-88324));
foreach(var (id,value) in new (int,byte[])[]{(6,new byte[347]),(7,dat),(8,new byte[720])}){
 var obj=new AssetFileInfo{PathId=id,TypeIdOrIndex=0,TypeId=114, ScriptTypeIndex=0};
 obj.SetNewData(value);
 assets.Metadata.AssetInfos.Add(obj);
}
var data=new MemoryStream(); assets.Write(new AssetsFileWriter(data));
var dir=AssetBundleDirectoryInfo.Create("CAB-11111111111111111111111111111111",true);
dir.SetNewData(data.ToArray());
var hdr=new AssetBundleHeader{Signature="UnityFS", Version=7, GenerationVersion="5.x.x", EngineVersion="2022.3.62f1",FileStreamHeader=new AssetBundleFSHeader{Flags=AssetBundleFSHeaderFlags.HasDirectoryInfo|AssetBundleFSHeaderFlags.BlockInfoNeedPaddingAtStart}};
var bun=new AssetBundleFile{Header=hdr,BlockAndDirInfo=new AssetBundleBlockAndDirInfo{Hash=new Hash128(new byte[16]),BlockInfos=Array.Empty<AssetBundleBlockInfo>(),DirectoryInfos=new(){dir}}};
using var mem=new MemoryStream();
bun.Write(new AssetsFileWriter(mem));
mem.Position=0;
var input=new AssetBundleFile();input.Read(new AssetsFileReader(mem));
using(var output=new AssetsFileWriter(File.Create(dest)))input.Pack(output,AssetBundleCompressionType.LZ4);

File.WriteAllBytes("fixture/YiXianPai.exe", Array.Empty<byte>());
Console.WriteLine("Synthetic fixture created.");
