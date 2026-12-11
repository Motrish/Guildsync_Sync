using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Guildsync;
internal sealed record UpdateRelease(string Repository,string Tag,long Build,string Commit);
internal static class AutoUpdater
{
    static string UpdateRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Guildsync");
    static string FailedFile => Path.Combine(UpdateRoot,"update-failed.txt");
    internal static string Commit => Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a=>a.Key=="GuildsyncCommit")?.Value??"";
    internal static long Build => long.TryParse(Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a=>a.Key=="GuildsyncBuild")?.Value,out long v)?v:0;
    internal static bool IsWowRunning()
    {
        foreach(var p in Process.GetProcesses()){
            using(p){
                try { if(p.ProcessName.StartsWith("Wow",StringComparison.OrdinalIgnoreCase)||p.ProcessName.StartsWith("WoWForever",StringComparison.OrdinalIgnoreCase))return true; }
                catch(InvalidOperationException){}
            }
        }
        return false;
    }
    internal static async Task<UpdateRelease> Latest(HttpClient http,string repo)
    {
        if(repo!="Guildwatch_Sync"&&repo!="Guildwatch_Addon")throw new ArgumentException("Unknown repository");
        using var req=new HttpRequestMessage(HttpMethod.Get,$"https://api.github.com/repos/Motrish/{repo}/releases/latest");
        req.Headers.UserAgent.ParseAdd("Guildwatch-AutoUpdate/1.0");req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var res=await http.SendAsync(req);res.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        string tag=doc.RootElement.GetProperty("tag_name").GetString()??"";
        var m=Regex.Match(tag,@"^auto-([1-9][0-9]{0,17})-([a-f0-9]{40})$");
        if(!m.Success||doc.RootElement.GetProperty("draft").GetBoolean()||doc.RootElement.GetProperty("prerelease").GetBoolean())throw new IOException("Kein gültiger automatischer Release.");
        return new(repo,tag,long.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),m.Groups[2].Value);
    }
    internal static async Task<string> Download(HttpClient http,UpdateRelease release,string name,string path,long maximum)
    {
        if((release.Repository,name) is not ("Guildwatch_Sync","Guildsync.exe") and not ("Guildwatch_Addon","Guildsync.zip"))throw new ArgumentException("Unknown asset");
        string url=$"https://github.com/Motrish/{release.Repository}/releases/download/{release.Tag}/{name}";
        using var hashResponse=await http.GetAsync(url+".sha256");hashResponse.EnsureSuccessStatusCode();
        string hash=(await hashResponse.Content.ReadAsStringAsync()).Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"";
        if(!Regex.IsMatch(hash,@"^[a-fA-F0-9]{64}$"))throw new IOException("Ungültige SHA-256-Prüfsumme.");
        try{
            using var res=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead);res.EnsureSuccessStatusCode();
            if(res.Content.Headers.ContentLength>maximum)throw new IOException("Update zu groß.");
            using(var src=await res.Content.ReadAsStreamAsync())
            using(var dst=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var buf=new byte[65536];long total=0;int n;
                while((n=await src.ReadAsync(buf))>0){total+=n;if(total>maximum)throw new IOException("Update zu groß.");await dst.WriteAsync(buf.AsMemory(0,n));}
            }
            using var file=File.OpenRead(path);
            if(!Convert.ToHexString(SHA256.HashData(file)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new IOException("Update-Prüfsumme stimmt nicht.");
            return hash;
        }catch{File.Delete(path);throw;}
    }
    internal static async Task<bool> PrepareClient(HttpClient http)
    {
        var release=await Latest(http,"Guildwatch_Sync");
        if(release.Commit==Commit||release.Build<=Build)return false;
        if(File.Exists(FailedFile)&&File.ReadAllText(FailedFile).Trim()==release.Commit)throw new IOException("Vorheriges Update fehlgeschlagen; warte auf einen neuen GitHub-Build.");
        string target=Environment.ProcessPath??throw new IOException("EXE-Pfad unbekannt.");
        if(!Path.GetFileName(target).Equals("Guildsync.exe",StringComparison.OrdinalIgnoreCase))throw new IOException("Auto-Update benötigt Guildsync.exe.");
        string staging=Path.Combine(Path.GetDirectoryName(target)!,".guildsync-update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        string file=Path.Combine(staging,"Guildsync.exe");
        try{
            string hash=await Download(http,release,"Guildsync.exe",file,200*1024*1024);
            var psi=new ProcessStartInfo(file){UseShellExecute=false,CreateNoWindow=true};
            foreach(string a in new[]{"--apply-update",target,Environment.ProcessId.ToString(CultureInfo.InvariantCulture),hash})psi.ArgumentList.Add(a);
            using var process=Process.Start(psi)??throw new IOException("Updater konnte nicht gestartet werden.");
            return true;
        }catch{try{Directory.Delete(staging,true);}catch{}throw;}
    }
    static void Swap(string source,string target,string backup)
    {
        string next=target+".new-"+Guid.NewGuid().ToString("N");
        try{File.Copy(source,next);File.Replace(next,target,backup);}finally{if(File.Exists(next))File.Delete(next);}
    }
    internal static bool SelfTest()
    {
        if(Build<=0||!Regex.IsMatch(Commit,@"^[a-f0-9]{40}$"))return false;
        string folder=Path.Combine(Path.GetTempPath(),"guildsync-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            string a=Path.Combine(folder,"new"),b=Path.Combine(folder,"current"),backup=b+".previous";
            File.WriteAllText(a,"new");File.WriteAllText(b,"old");File.WriteAllText(backup,"older");
            Swap(a,b,backup);
            if(File.ReadAllText(b)!="new"||File.ReadAllText(backup)!="old")return false;
            File.Copy(backup,b,true);
            return File.ReadAllText(b)=="old";
        }catch{return false;}finally{try{Directory.Delete(folder,true);}catch{}}
    }
    internal static void Apply(string[] args)
    {
        string? backup=null,target=null;bool replaced=false,oldExited=false;
        try{
            if(args.Length!=4||!int.TryParse(args[2],out int pid)||!Regex.IsMatch(args[3],@"^[a-fA-F0-9]{64}$"))throw new IOException("Ungültige Updateparameter.");
            string source=Environment.ProcessPath??throw new IOException("Updaterpfad fehlt.");
            target=Path.GetFullPath(args[1]);
            string stage=Path.GetDirectoryName(source)!;
            if(!Path.GetFileName(stage).StartsWith(".guildsync-update-",StringComparison.Ordinal)||!string.Equals(Path.GetDirectoryName(stage),Path.GetDirectoryName(target),StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(target).Equals("Guildsync.exe",StringComparison.OrdinalIgnoreCase))throw new IOException("Ungültiger Installationspfad.");
            using(var f=File.OpenRead(source))if(!Convert.ToHexString(SHA256.HashData(f)).Equals(args[3],StringComparison.OrdinalIgnoreCase))throw new IOException("Prüfsumme ungültig.");
            try{using var old=Process.GetProcessById(pid);if(!old.WaitForExit(60000))throw new IOException("Guildsync wurde nicht beendet.");}catch(ArgumentException){}
            oldExited=true;
            backup=target+".previous";
            Swap(source,target,backup);replaced=true;
            using var app=Process.Start(new ProcessStartInfo(target,"--tray"){UseShellExecute=false})??throw new IOException("Neustart fehlgeschlagen.");
            if(app.WaitForExit(8000))throw new IOException("Neue Version wurde vorzeitig beendet.");
            try{File.Delete(FailedFile);}catch{}
        }catch(Exception e){
            if(replaced&&target!=null&&backup!=null&&File.Exists(backup)){
                try{File.Copy(backup,target,true);}catch{oldExited=false;}
            }
            try{Directory.CreateDirectory(UpdateRoot);File.WriteAllText(FailedFile,Commit);File.AppendAllText(Path.Combine(UpdateRoot,"update.log"),DateTime.Now+" "+e.Message+Environment.NewLine);}catch{}
            if(oldExited&&target!=null&&File.Exists(target))try{Process.Start(new ProcessStartInfo(target,"--tray"){UseShellExecute=false});}catch{}
        }
    }
    internal static void Cleanup()
    {
        try{
            string dir=Path.GetDirectoryName(Environment.ProcessPath!)!;
            foreach(string stage in Directory.EnumerateDirectories(dir,".guildsync-update-*")){
                if(Directory.GetLastWriteTimeUtc(stage)<DateTime.UtcNow.AddDays(-1))try{Directory.Delete(stage,true);}catch{}
            }
        }catch{}
    }
}
