using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Guildsync;
internal sealed record SyncHistoryEntry(string Name,string Realm,DateTime? LastSync,DateTime? LastGinvite,int Events,int Participants,string Ginvite);
internal static class SyncHistory
{
    internal static string Id(string protectedKey)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(protectedKey)));
    internal static Dictionary<string,SyncHistoryEntry> Read(string file)
    {
        try {
            if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)return new();
            return JsonSerializer.Deserialize<Dictionary<string,SyncHistoryEntry>>(File.ReadAllText(file))??new();
        }catch(IOException){return new();}catch(UnauthorizedAccessException){return new();}catch(JsonException){return new();}
    }
    internal static void Write(string file,Dictionary<string,SyncHistoryEntry> data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file+".tmp",JsonSerializer.Serialize(data));
        File.Move(file+".tmp",file,true);
    }
}
