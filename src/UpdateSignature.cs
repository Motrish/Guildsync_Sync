using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Guildsync;
internal static class UpdateSignature
{
    internal static byte[] Manifest(string repository,string tag,string asset,string hash)
    {
        if((repository,asset) is not ("Guildwatch_Sync","Guildsync.exe") and not ("Guildwatch_Addon","Guildsync.zip"))throw new IOException("Ungültige Updatequelle.");
        if(!Regex.IsMatch(tag,@"\Aauto-[1-9][0-9]{0,17}-[a-f0-9]{40}\z")||!Regex.IsMatch(hash,@"\A[a-fA-F0-9]{64}\z"))throw new IOException("Ungültiges Update-Manifest.");
        return Encoding.ASCII.GetBytes(repository+"\n"+tag+"\n"+asset+"\n"+hash.ToUpperInvariant()+"\n");
    }
    internal static void Verify(string publicPem,string repository,string tag,string asset,string hash,byte[] signature)
    {
        using var rsa=RSA.Create();
        if(publicPem.Contains("PRIVATE KEY",StringComparison.Ordinal))throw new IOException("Nur einen öffentlichen Update-Schlüssel installieren.");
        rsa.ImportFromPem(publicPem);
        if(rsa.KeySize<2048||signature.Length!=rsa.KeySize/8||!rsa.VerifyData(Manifest(repository,tag,asset,hash),signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
            throw new IOException("Update-Signatur ungültig.");
    }
}
