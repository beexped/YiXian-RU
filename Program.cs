using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using Microsoft.Win32;

static class Program {
    const string Win="StandaloneWindows64";
    static string Aa(string root)=>Path.Combine(root,"YiXianPai_Data","StreamingAssets","aa");
    static bool IsGame(string root)=>Directory.Exists(Path.Combine(Aa(root),Win)) && File.Exists(Path.Combine(root,"YiXianPai.exe"));
    static string Clean(string input) {
        string p=Path.GetFullPath(input.Trim().Trim('"'));
        if(File.Exists(p))p=Path.GetDirectoryName(p)!;
        return Path.TrimEndingDirectorySeparator(p);
    }
    static string? ReadRegistry(string key,string name) {
        if(OperatingSystem.IsWindows())try{return Registry.GetValue(key,name,null) as string;}catch{}
        return null;
    }
    static IEnumerable<string> Find(){
        var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? s){if(!string.IsNullOrWhiteSpace(s) && Directory.Exists(s))dirs.Add(s);}
        Add(ReadRegistry(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath"));
        Add(ReadRegistry(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));
        foreach(var drive in DriveInfo.GetDrives()){
            if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)continue;
            Add(Path.Combine(drive.Name,"SteamLibrary"));Add(Path.Combine(drive.Name,"Steam"));
        }
        foreach(string folder in dirs.ToArray()){
            try{
                var vdf=Path.Combine(folder,"steamapps","libraryfolders.vdf");
                if(File.Exists(vdf))foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase))
                    Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            }catch{}
        }
        yield return Clean(AppContext.BaseDirectory);
        yield return Clean(Environment.CurrentDirectory);
        foreach(var dir in dirs){
            string baseDir=Path.Combine(dir,"steamapps"),manifest=Path.Combine(baseDir,"appmanifest_1948800.acf");
            string? game=null;
            try{
                if(File.Exists(manifest))game=Regex.Match(File.ReadAllText(manifest),"\"installdir\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase).Groups[1].Value;
            }catch{}
            if(!string.IsNullOrEmpty(game) && game==Path.GetFileName(game))yield return Path.Combine(baseDir,"common",game);
            yield return Path.Combine(baseDir,"common","YiXianPai");
        }
    }
    static string? GetRoot(string[] args) {
        if(args.Length>0 && IsGame(Clean(args[0])))return Clean(args[0]);
        var roots=Find().Where(IsGame).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(roots.Count==1)return roots[0];
        if(roots.Count>1)foreach(string p in roots)Console.WriteLine("  "+p);
        Console.WriteLine("В Steam откройте свойства Yi Xian → Установленные файлы → Обзор.");
        Console.Write("Перетащите сюда YiXianPai.exe или вставьте путь к папке игры и нажмите Enter.\n> ");
        string? s=Console.ReadLine();
        if(string.IsNullOrWhiteSpace(s))return null;
        if(!IsGame(Clean(s)))throw new Exception("В папке нет YiXianPai.exe или каталога StandaloneWindows64.");
        return Clean(s);
    }
    static void CheckClosed(){
        if(Process.GetProcessesByName("YiXianPai").Length!=0)throw new Exception("Закройте Yi Xian и запустите программу ещё раз.");
    }
    static string Hash(string path) {
        using var s=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }
    static string Locate(string aa) {
        var items=new DirectoryInfo(Path.Combine(aa,Win)).GetFiles("*.bundle").Where(f=>f.Length is > 180000 and < 192000000)
            .OrderBy(f=>Math.Abs(f.Length-2600000L)).ToArray();
        int skipped=0;string? first=null;
        foreach(var f in items) {
            if(f.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
            try{
                using var a=new Archive(f.FullName);
                if(a.Table!=null) return f.FullName;
            }catch(Exception e) when (e is not OutOfMemoryException){skipped++;first??=e.Message;}
        }
        throw new Exception($"Архив с таблицей I2 не найден. Проверено файлов — {items.Length}, ошибок чтения — {skipped}. "+first);
    }
    static void ReplaceChecked(string source,string hash,string target,string expected){
        if(Hash(target)!=expected || Hash(source)!=hash)throw new IOException("Файлы изменились во время операции. Закройте игру и проверьте обновления Steam.");
        if((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)throw new IOException("Ссылка вместо файла игры.");
        string tmp=target+".yxru-"+Guid.NewGuid().ToString("N");
        try{
            File.Copy(source,tmp);
            if(Hash(tmp)!=hash)throw new IOException("Ошибка контрольного чтения.");
            File.Move(tmp,target,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static bool Restore(string aa,string backups,bool run){
        if(!Directory.Exists(backups))return false;
        string cat=Path.Combine(aa,"catalog.json");
        bool found=false;
        foreach(var record in Directory.GetFiles(backups,"*.record").OrderByDescending(File.GetLastWriteTimeUtc)){
            var line=File.ReadAllLines(record);
            if(line.Length!=5 || !Regex.IsMatch(line[0],@"^[\w.\-]+\.bundle$") || line.Skip(1).Any(x=>x!="-" && !Regex.IsMatch(x,"^[0-9A-F]{64}$")))continue;
            string target=Path.Combine(aa,Win,line[0]), folder=Path.ChangeExtension(record,null)!;
            string now=File.Exists(target)?Hash(target):"";
            string catnow=line[3]!="-" && File.Exists(cat)?Hash(cat):"";
            bool one=now==line[2],two=catnow==line[4];
            if(!one&&!two)continue;
            if(!run)return true;
            if(two && !one && now!=line[1])throw new Exception("Steam изменил языковой архив. Чтобы избежать отката на старую версию, восстановите файлы через Steam.");
            if(one && line[3]!="-" && !two && catnow!=line[3])throw new Exception("Steam изменил каталог. Восстановите файлы через Steam.");
            var b=Path.Combine(folder,"original.bak");var c=Path.Combine(folder,"catalog.bak");
            if((one && Hash(b)!=line[1]) || (two && Hash(c)!=line[3]))throw new Exception("Копия повреждена. Используйте проверку файлов Steam.");
            CheckClosed();
            if(one)ReplaceChecked(b,line[1],target,now);
            if(two)ReplaceChecked(c,line[3],cat,catnow);
            Console.WriteLine("Восстановлены исходные файлы этой версии игры.");
            found=true;break;
        }
        return found;
    }
    static void Install(string root,string mode){
        string aa=Aa(root), backups=Path.Combine(root,"YiXian-RU.backup");
        CheckClosed();
        if(mode=="2"){
            if(!Restore(aa,backups,true))Console.WriteLine("Установленный перевод этой версии не найден. Файлы не изменены.");
            return;
        }
        if(Restore(aa,backups,false))throw new Exception("Перевод уже установлен. Для замены сначала выполните пункт 2.");
        Console.WriteLine("Ищу таблицу локализации в ресурсах Unity…");
        string path=Locate(aa),catalog=Path.Combine(aa,"catalog.json");
        string before=Hash(path),beforeCat=File.Exists(catalog)?Hash(catalog):"-";
        var lang=new Lang();
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        string tmpcat=tmp+".cat";
        try{
            using(var src=new Archive(path)){
                var change=lang.Process(src.Table!,mode=="3");
                Console.WriteLine(lang.Summary);
                if(mode=="4"){
                    Console.WriteLine("Режим проверки. Ресурсы игры не изменены.");
                    if(lang.Unknown.Count>0) {
                        var dest=Path.Combine(Path.GetTempPath(),"YiXian-untranslated-"+Guid.NewGuid().ToString("N")[..8]+".txt");
                        File.WriteAllLines(dest,lang.Unknown,Encoding.UTF8);
                        Console.WriteLine("Строки, для которых нет перевода, сохранены здесь\n"+dest);
                    }
                    return;
                }
                Console.WriteLine("Собираю архив и проверяю результат…");
                src.Create(tmp,change);
            }
            var newCat=Catalog.Update(catalog,path,tmp);
            if(newCat!=null)File.WriteAllBytes(tmpcat,newCat);
            string after=Hash(tmp),afterCat=newCat!=null?Hash(tmpcat):"-";
            string folder=Path.Combine(backups,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string b=Path.Combine(folder,"original.bak"),c=Path.Combine(folder,"catalog.bak");
            File.Copy(path,b);if(newCat!=null)File.Copy(catalog,c);
            if(Hash(b)!=before || (newCat!=null && Hash(c)!=beforeCat))throw new IOException("Ошибка проверки резервной копии.");
            File.WriteAllLines(folder+".record",new[]{Path.GetFileName(path),before,after,newCat!=null?beforeCat:"-",afterCat});
            CheckClosed();
            if((File.Exists(catalog)?Hash(catalog):"-")!=beforeCat)throw new IOException("Steam обновил каталог во время установки.");
            ReplaceChecked(tmp,after,path,before);
            try{if(newCat!=null)ReplaceChecked(tmpcat,afterCat,catalog,beforeCat);}
            catch{ReplaceChecked(b,before,path,after);throw;}
            Console.WriteLine("\nГотово. Запустите Yi Xian через Steam и выберите English.");
            Console.WriteLine("Копия оригинала в "+backups+"\nДля отката запустите этот файл снова и выберите 2.");
        }finally{
            if(File.Exists(tmp))File.Delete(tmp);
            if(File.Exists(tmpcat))File.Delete(tmpcat);
        }
    }
    public static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        Console.InputEncoding=new UTF8Encoding(false);
        try{
            Console.WriteLine("Yi Xian    /    Русский перевод    ·    0.1    /    Steam x64\n");
            if(args.Length>0 && args[0]=="--licenses"){
                using var input=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("YiXianRU.Licenses.txt")!);
                Console.WriteLine(input.ReadToEnd());return 0;
            }
            var root=GetRoot(args);
            if(root==null)return 0;
            Console.WriteLine(root+"\n");
            Console.WriteLine("Неофициальная версия. Часть текста переведена автоматически.");
            Console.WriteLine("Язык в игре — English. Изменяются языковой архив и при необходимости\nзапись о нём в каталоге Unity. Сначала сохраняется резервная копия.\n");
            Console.WriteLine("  1   Установить русский перевод\n  2   Вернуть оригинал\n  3   Русский латиницей, если вместо букв квадраты\n  4   Проверить совместимость и выгрузить пропущенные строки\n  0   Выйти\n");
            Console.Write("Выберите пункт и нажмите Enter > ");
            string? mode=Console.ReadLine()?.Trim();
            if(mode is "1" or "2" or "3" or "4")Install(root,mode);
            else return 0;
            return 0;
        }catch(Exception e){
            Console.WriteLine("\nОперация остановлена. "+e.Message);
            Console.WriteLine("Если игра перестала запускаться, выберите 2 или проверьте целостность файлов в Steam.");
            return 1;
        }finally{
            if(!Console.IsInputRedirected){Console.Write("\nEnter — закрыть ");Console.ReadLine();}
        }
    }
}
