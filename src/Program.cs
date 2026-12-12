using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Guildsync;
static class Program
{
    [STAThread] static void Main(string[] args)
    {
        if(args.Length>0&&args[0]=="--apply-update"){AutoUpdater.Apply(args);return;}
        if(args.Length>0&&args[0]=="--self-test"){ApplicationConfiguration.Initialize();Environment.ExitCode=AutoUpdater.SelfTest()&&MainForm.PopupSelfTest()?0:1;return;}
        ApplicationConfiguration.Initialize();
        using var mutex = new Mutex(true, "Guildsync.Desktop.SingleInstance", out bool first);
        if (!first) return;
        AutoUpdater.Cleanup();
        Application.Run(new MainForm());
    }
}
sealed record Config(string WowPath = "", string ProtectedKey = "", bool Autostart = false, bool Tray = true, bool ImportGinvite = false, bool ImportGuildViews = false, bool AutoClient = true, bool AutoAddon = false, string[]? AdditionalKeys = null);
sealed partial class MainForm : Form
{
    const string Server = "https://guildsync.motrish.de";
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Guildsync");
    static readonly string ConfigPath = Path.Combine(Root, "settings.json");
    static readonly Color Bg = Color.FromArgb(11,23,39), PanelColor = Color.FromArgb(20,41,66), Gold = Color.FromArgb(230,187,101), Fore = Color.FromArgb(226,233,241);
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    readonly HttpClient github = new() { Timeout = TimeSpan.FromSeconds(60) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15000 };
    readonly TextBox path = new(), token = new();
    readonly Label state = new(), details = new(), guild = new(), addon = new();
    readonly CheckBox startup = new(), tray = new(), ginvite = new(), guildViews = new(), autoClient = new(), autoAddon = new();
    readonly Label ginviteState = new(), updateState = new(), realmState = new();
    DateTime nextUpdate = DateTime.MinValue;
    bool checkingUpdates;
    Button sync = null!, install = null!, save = null!;
    NotifyIcon notify = null!;
    Dictionary<string,string> uploaded = new(StringComparer.OrdinalIgnoreCase);
    Config config = new();
    bool working, closing;
    string lastGuild = "";

    public MainForm()
    {
        BuildPopup();
        timer.Tick+=async(_,_)=>{await Sync(false);await CheckUpdates(false);};
        Shown+=async(_,_)=>{
            LoadConfig();
            timer.Start();
            if(Environment.GetCommandLineArgs().Contains("--tray"))Hide();else ShowWindow();
            await Sync(false);await CheckUpdates(false);
        };
    }
    static void Open(string url)=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    void Report(string headline,string message,bool ok=false){state.Text=headline;state.ForeColor=ok?Color.LightGreen:Gold;details.Text=message;if(activeConnection!=null){activeConnection.Status=headline;activeConnection.Detail=message;activeConnection.Healthy=ok;}}
    static string Protect(string value)=>Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
    static string Unprotect(string value)=>Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value),null,DataProtectionScope.CurrentUser));
    static string ResolveRoot(string value)
    {
        if(string.IsNullOrWhiteSpace(value))throw new IOException("WoW-Ordner fehlt.");
        string full=Path.GetFullPath(value.Trim());
        if(Directory.Exists(Path.Combine(full,"_forever_","Interface")))full=Path.Combine(full,"_forever_");
        if(!Directory.Exists(Path.Combine(full,"Interface")))throw new IOException("Kein WoW-Interface-Ordner gefunden.");
        return full;
    }
    void LoadConfig()
    {
        try{
            if(File.Exists(ConfigPath))config=JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigPath))??new();
            path.Text=config.WowPath; pendingKeys.Clear();pendingKeys.AddRange(ConfiguredKeys(config));RestoreSyncHistory();RefreshKeyList();RefreshGuildCards();
            startup.Checked=config.Autostart;tray.Checked=config.Tray;ginvite.Checked=config.ImportGinvite;guildViews.Checked=config.ImportGuildViews;autoClient.Checked=config.AutoClient;autoAddon.Checked=config.AutoAddon;UpdateAddonLabel();
        }catch(Exception e){Report("Konfiguration prüfen",e.Message);}
    }
    bool Save()
    {
        try{
            if(working){settingsMessage.Text="Synchronisation läuft. Einstellungen danach speichern.";return false;}
            string wow=ResolveRoot(path.Text);
            if(!string.IsNullOrWhiteSpace(token.Text))AddPendingKey();
            var next=new Config(wow,pendingKeys.FirstOrDefault()??"",startup.Checked,true,ginvite.Checked,guildViews.Checked,autoClient.Checked,autoAddon.Checked,pendingKeys.Skip(1).ToArray());
            Directory.CreateDirectory(Root);File.WriteAllText(ConfigPath+".tmp",JsonSerializer.Serialize(next));File.Move(ConfigPath+".tmp",ConfigPath,true);
            config=next;path.Text=wow;nextUpdate=DateTime.MinValue;
            using var run=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true);
            if(config.Autostart)run?.SetValue("Guildsync","\""+Environment.ProcessPath+"\" --tray");else run?.DeleteValue("Guildsync",false);
            foreach(var c in connections.Values)c.Uploaded.Clear();RefreshGuildCards();SaveSyncHistory();UpdateAddonLabel();return true;
        }catch(Exception e){Report("Einstellungen prüfen",e.Message);settingsMessage.Text=e.Message;return false;}
    }
    void UpdateAddonLabel()
    {
        string dir=Path.Combine(path.Text,"Interface","AddOns","Guildsync");
        string stamp=Path.Combine(dir,".guildsync-release");
        addon.Text=File.Exists(Path.Combine(dir,"Guildsync.toc"))?"Addon: installiert"+(File.Exists(stamp)?" · "+File.ReadAllText(stamp).Trim().Split('-').ElementAtOrDefault(1):""):"Addon: nicht installiert";
    }
    static string ReadPayload(string file)
    {
        var info=new FileInfo(file);
        if(info.Length>5*1024*1024)throw new IOException("Exportdatei zu groß.");
        string raw=File.ReadAllText(file,Encoding.UTF8);
        var match=Regex.Match(raw,@"\[""payload""\]\s*=\s*""((?:\\.|[^""\\])*)""",RegexOptions.Singleline,TimeSpan.FromSeconds(2));
        if(!match.Success)throw new IOException("Kein Guildwatch-Export gefunden.");
        string s=match.Groups[1].Value;var b=new StringBuilder();
        for(int i=0;i<s.Length;i++){
            char ch=s[i];if(ch!='\\'){b.Append(ch);continue;}
            if(++i>=s.Length)throw new IOException("Unvollständige Lua-Zeichenfolge.");
            ch=s[i];
            if(ch is >= '0' and <= '9'){int v=ch-'0';for(int j=0;j<2&&i+1<s.Length&&s[i+1] is >= '0' and <= '9';j++)v=v*10+s[++i]-'0';if(v>255)throw new IOException("Ungültiges Lua-Escape.");b.Append((char)v);}
            else b.Append(ch switch{'n'=>'\n','r'=>'\r','t'=>'\t','"'=>'"','\\'=>'\\',_=>throw new IOException("Unbekanntes Lua-Escape.")});
        }
        return b.ToString();
    }
    HttpRequestMessage Request(HttpMethod method,string route,string key)
    {
        var r=new HttpRequestMessage(method,Server+route);r.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);return r;
    }
    static string ReadString(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    static string DetectedRealm(JsonElement e)
    {
        string region=ReadString(e,"region"),ruleset=ReadString(e,"ruleset"),faction=ReadString(e,"faction");
        if(new[]{"EU","US","KR","TW","CN"}.Contains(region)&&new[]{"PvE","PvP","RP-PvE","RP-PvP","Hardcore"}.Contains(ruleset)&&new[]{"Alliance","Horde"}.Contains(faction))
            return $"Forever:{region}:{ruleset}:{faction}";
        return "";
    }
    void ShowRealm(string realm)
    {
        var p=realm.Split(':');
        realmState.Text=p.Length==4&&p[0]=="Forever"?$"{p[1]} · {p[2]} · {(p[3]=="Alliance"?"Allianz":"Horde")}":"Region · Regelwerk · Fraktion: noch nicht erkannt";
    }
    async Task Sync(bool force)
    {
        if(working||closing)return;
        var keys=ConfiguredKeys(config).ToArray();
        if(keys.Length==0){Report("Nicht eingerichtet","Upload-Key und WoW-Ordner unter Einstellungen hinterlegen.");RefreshGuildCards();return;}
        working=true;sync.Enabled=false;save.Enabled=false;install.Enabled=false;RefreshOverview();
        try{
            foreach(string protectedKey in keys){
                if(closing)break;
                if(!connections.TryGetValue(protectedKey,out var connection))connections[protectedKey]=connection=new();
                activeConnection=connection;uploaded=connection.Uploaded;lastGuild=connection.Identity;
                ginviteState.Text=connection.Ginvite;
                try{await SyncConnection(protectedKey,force);}
                finally{
                    connection.Identity=lastGuild;connection.Ginvite=ginviteState.Text;
                    activeConnection=null;
                    if(!closing&&!IsDisposed)RefreshGuildCards();
                }
            }
        }finally{
            activeConnection=null;working=false;
            if(!closing&&!IsDisposed){sync.Enabled=true;save.Enabled=true;install.Enabled=true;RefreshGuildCards();}
        }
    }
    async Task SyncConnection(string protectedKey,bool force)
    {
        try{
            string key=Unprotect(protectedKey);
            using var statusRequest=Request(HttpMethod.Get,"/api/v1/sync/status",key);
            using var statusResponse=await http.SendAsync(statusRequest);statusResponse.EnsureSuccessStatusCode();
            using var status=JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
            string expectedGuild=status.RootElement.GetProperty("guild").GetString()??"";
            string realm=status.RootElement.GetProperty("realm").GetString()??"";
            if(lastGuild!=expectedGuild+"|"+realm){uploaded.Clear();lastGuild=expectedGuild+"|"+realm;}
            guild.Text=$"Gilde: {expectedGuild}";ShowRealm(realm);activeConnection!.Name=expectedGuild;activeConnection.Realm=realmState.Text;
            string accounts=Path.Combine(config.WowPath,"WTF","Account");
            if(!Directory.Exists(accounts)){Report("Warte auf WoW","Noch keine Account-Daten vorhanden.");return;}
            var files=Directory.EnumerateDirectories(accounts).Select(x=>Path.Combine(x,"SavedVariables","Guildsync.lua")).Where(File.Exists);
            var candidates=new List<(string File,string Payload,long Timestamp,int Events,int Participants,string Identity)>();
            foreach(string file in files){
                try{
                    string payload=ReadPayload(file);using var doc=JsonDocument.Parse(payload);var o=doc.RootElement;
                    if(o.GetProperty("schemaVersion").GetInt32()!=1||!string.Equals(o.GetProperty("guild").GetString(),expectedGuild,StringComparison.OrdinalIgnoreCase))continue;
                    string identity=DetectedRealm(o),transport=ReadString(o,"realm");
                    bool typed=realm.StartsWith("Forever:",StringComparison.Ordinal);
                    if(typed?(identity!=realm||(transport!="Forever"&&transport!=realm)):!string.Equals(transport,realm,StringComparison.OrdinalIgnoreCase))continue;
                    var events=o.GetProperty("events");int participants=events.EnumerateArray().Sum(e=>e.TryGetProperty("participants",out var p)&&p.ValueKind==JsonValueKind.Array?p.GetArrayLength():0);
                    candidates.Add((file,payload,o.GetProperty("exportedAt").GetInt64(),events.GetArrayLength(),participants,identity));
                }catch(Exception e) when(e is IOException or JsonException or InvalidOperationException or KeyNotFoundException or UnauthorizedAccessException){continue;}
            }
            if(candidates.Count==0){if(!realm.StartsWith("Forever:",StringComparison.Ordinal))await SyncGinvite(accounts,expectedGuild,realm,key,force);Report("Warte auf Export","Kein Export für diese Gilde und Realm-Identität. Addon aktualisieren und nach abgeschlossenem Scan /reload ausführen oder WoW verlassen.");return;}
            if(realm=="Forever"&&candidates.Where(c=>c.Identity.Length>0).Select(c=>c.Identity).Distinct().Count()>1){
                Report("Mehrere Realm-Identitäten","Gleichnamige Gilden in mehreren Regelwerken gefunden. Keine automatische Zuordnung möglich.");return;
            }
            var candidate=candidates.OrderByDescending(c=>c.Identity.Length>0).ThenByDescending(c=>c.Timestamp).First();
            string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(candidate.Payload)));
            if(!force&&uploaded.TryGetValue(candidate.File,out var prev)&&prev==hash){
                await SyncGinvite(accounts,expectedGuild,realm,key,force,candidate.File);Report("Aktuell","Keine Änderungen am Kalenderexport.",true);return;
            }
            using var req=Request(HttpMethod.Post,"/api/v1/sync/calendar",key);
            req.Content=new StringContent(candidate.Payload,Encoding.UTF8,"application/json");
            using var res=await http.SendAsync(req);res.EnsureSuccessStatusCode();
            using var result=JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            uploaded[candidate.File]=hash;
            string assigned=ReadString(result.RootElement,"realm");if(assigned.Length>0)realm=assigned;
            ShowRealm(realm);activeConnection!.Realm=realmState.Text;
            lastGuild=expectedGuild+"|"+realm;
            await SyncGinvite(accounts,expectedGuild,realm,key,force,candidate.File);
            bool accepted=result.RootElement.GetProperty("accepted").GetBoolean();
            activeConnection!.LastSync=DateTime.Now;activeConnection.Events=candidate.Events;activeConnection.Participants=candidate.Participants;
            SaveSyncHistory();
            Report(accepted?"Synchronisiert":"Server bereits aktuell",$"{candidate.Events} Termine · {candidate.Participants} Teilnehmereinträge\nGeprüft: {DateTime.Now:HH:mm:ss}",true);
        }catch(Exception e){Report("Synchronisation fehlgeschlagen",e.Message);}
    }
    async Task SyncGinvite(string accounts,string expectedGuild,string realm,string key,bool force,string? calendarFile=null)
    {
        if(activeConnection!=null)activeConnection.GinviteError=false;
        if(!config.ImportGinvite){ginviteState.Text="Ginvite: deaktiviert";return;}
        try{
            var candidates=new List<(string File,GinviteSnapshot Data)>();
            // Parse only explicitly enabled files and send the scoped, allow-listed DTO.
            foreach(string account in Directory.EnumerateDirectories(accounts)){
                if(realm.StartsWith("Forever:",StringComparison.Ordinal)&&(calendarFile==null||!string.Equals(Path.Combine(account,"SavedVariables","Guildsync.lua"),calendarFile,StringComparison.OrdinalIgnoreCase)))continue;
                string file=Path.Combine(account,"SavedVariables","GinviteGuildOS.lua");
                if(!File.Exists(file))continue;
                try{
                    var data=await Task.Run(()=>GinviteImporter.Read(file,expectedGuild,realm,config.ImportGuildViews));
                    if(data is not null)candidates.Add((file,data));
                }catch(Exception e) when(e is IOException or FormatException or UnauthorizedAccessException){ginviteState.Text="Ginvite: Datei nicht lesbar"; }
            }
            if(candidates.Count==0){ginviteState.Text="Ginvite: keine eindeutigen Gildendaten";if(activeConnection!=null)activeConnection.GinviteError=true;return;}
            var latest=candidates.OrderByDescending(c=>c.Data.exportedAt).First();
            string payload=JsonSerializer.Serialize(latest.Data);
            string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
            if(!force&&uploaded.TryGetValue(latest.File,out var prev)&&prev==hash){ginviteState.Text=$"Ginvite: {latest.Data.characters.Count} Charaktere · {latest.Data.crafters.Sum(c=>c.professions.Sum(p=>p.recipes.Count))} Rezeptzuordnungen";return;}
            using var req=Request(HttpMethod.Post,"/api/v1/sync/ginvite",key);
            req.Content=new StringContent(payload,Encoding.UTF8,"application/json");
            using var res=await http.SendAsync(req);res.EnsureSuccessStatusCode();
            uploaded[latest.File]=hash;
            if(activeConnection!=null)activeConnection.LastGinvite=DateTime.Now;
            ginviteState.Text=$"Ginvite: {latest.Data.characters.Count} Charaktere · {latest.Data.crafters.Sum(c=>c.professions.Sum(p=>p.recipes.Count))} Rezeptzuordnungen";
            if(activeConnection!=null)activeConnection.Ginvite=ginviteState.Text;
            SaveSyncHistory();
        }catch(Exception e){ginviteState.Text="Ginvite: "+e.Message;if(activeConnection!=null)activeConnection.GinviteError=true;}
    }
    async Task CheckUpdates(bool force)
    {
        if(working||checkingUpdates||closing||(!force&&DateTime.UtcNow<nextUpdate))return;
        if(!force&&!config.AutoClient&&!config.AutoAddon){updateState.Text="Automatische Updates deaktiviert";return;}
        checkingUpdates=true;nextUpdate=DateTime.UtcNow.AddMinutes(5);
        try{
            if(force||config.AutoClient){
                working=true;sync.Enabled=false;save.Enabled=false;install.Enabled=false;
                try{
                    updateState.Text="Prüfe Client-Updates …";
                    if(await AutoUpdater.PrepareClient(github)){
                        updateState.Text="Client-Update installiert sich beim Neustart …";
                        closing=true;Close();return;
                    }
                    updateState.Text="Client ist aktuell";
                }catch(Exception e){updateState.Text="Client-Update: "+e.Message;}
                finally{working=false;if(!closing){sync.Enabled=true;save.Enabled=true;install.Enabled=true;}}
            }
            if(config.AutoAddon&&!string.IsNullOrWhiteSpace(config.WowPath)){
                await InstallAddon(true);
            }
        }finally{checkingUpdates=false;}
    }
    async Task InstallAddon(bool automatic=false)
    {
        if(working)return;
        working=true;install.Enabled=false;save.Enabled=false;sync.Enabled=false;
        string? download=null;
        try{
            string wow=ResolveRoot(automatic?config.WowPath:path.Text);
            var release=await AutoUpdater.Latest(github,"Guildwatch_Addon");
            string dest=Path.Combine(wow,"Interface","AddOns","Guildsync");
            string marker=Path.Combine(dest,".guildsync-release");
            if(File.Exists(marker)&&File.Exists(Path.Combine(dest,"Guildsync.toc"))&&File.Exists(Path.Combine(dest,"Guildsync.lua"))){
                string current=File.ReadAllText(marker).Trim();
                if(current==release.Tag||(long.TryParse(current.Split('-').ElementAtOrDefault(1),out long build)&&build>=release.Build)){UpdateAddonLabel();return;}
            }
            addon.Text="Addon: lade geprüften GitHub-Release …";
            Directory.CreateDirectory(Root);
            download=Path.Combine(Root,"addon-"+Guid.NewGuid().ToString("N")+".zip");
            await AutoUpdater.Download(github,release,"Guildsync.zip",download,10*1024*1024);
            using var zip=ZipFile.OpenRead(download);
            string staging=Path.Combine(Path.GetDirectoryName(dest)!,".guildsync-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try{
                foreach(var name in new[]{"Guildsync.toc","Guildsync.lua"}){
                    var e=zip.Entries.SingleOrDefault(x=>x.FullName=="Guildsync/"+name)??throw new IOException("Addon-Datei fehlt: "+name);
                    if(e.Length>2*1024*1024)throw new IOException("Addon-Datei zu groß.");
                    e.ExtractToFile(Path.Combine(staging,name));
                }
                File.WriteAllText(Path.Combine(staging,".guildsync-release"),release.Tag);
                // Keep backups outside Interface/AddOns so WoW cannot load a duplicate addon.
                string backup=Path.Combine(Root,"addon-backups",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(wow))).Substring(0,16));
                if(Directory.Exists(backup))Directory.Delete(backup,true);
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                // WoW and LocalAppData may reside on different drives.
                if(Directory.Exists(dest)){
                    Directory.CreateDirectory(backup);
                    foreach(var name in new[]{"Guildsync.toc","Guildsync.lua",".guildsync-release"})if(File.Exists(Path.Combine(dest,name)))File.Copy(Path.Combine(dest,name),Path.Combine(backup,name));
                }
                string previous=Path.Combine(Path.GetDirectoryName(dest)!,".guildsync-old-"+Guid.NewGuid().ToString("N"));
                if(Directory.Exists(dest))Directory.Move(dest,previous);
                try{Directory.Move(staging,dest);}catch{if(Directory.Exists(previous)&&!Directory.Exists(dest))Directory.Move(previous,dest);throw;}
                if(Directory.Exists(previous))Directory.Delete(previous,true);
                UpdateAddonLabel();addon.Text+=" · In WoW /reload ausführen";
            }finally{if(Directory.Exists(staging))Directory.Delete(staging,true);}
        }catch(Exception e){addon.Text="Addon-Update: "+e.Message;}
        finally{if(download!=null)try{File.Delete(download);}catch{}working=false;install.Enabled=true;save.Enabled=true;sync.Enabled=true;}
    }
}
