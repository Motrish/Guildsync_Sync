using Guildsync;
var path = Path.GetTempFileName();
try {
    File.WriteAllText(path, """
    GinviteGuildOSDB = {
        ["profile"] = {["secret"] = "ignore me",},
        ["guilds"] = {
            ["Example Guild-REALM1"] = {
                ["seen"] = 1796942272,
                ["levels"] = {["Älterer Name"] = 60,["Second Character"] = 42,},
                ["records"] = {
                    ["M"] = {["Älterer Name"] = {["ro"] = "TH",["sp"] = "Protection",["m"] = "Second Character",},},
                    ["K"] = {["Älterer Name"] = {["t"] = 1796942272, ["p"] = {
                        {["l"]=186,["s"]=300,["m"]=300,["n"]="Mining",["i"]="21t:26w,21t:26w",},
                        {["l"]=333,["s"]=300,["m"]=300,["n"]="Enchanting",["e"]="5q2,5q2",},
                    },},},
                    ["L"] = {["loot1"] = {["p"]="Älterer Name",["i"]=2840,["t"]=1796942272,["cl"]="MAGE",["q"]=2,},},
                    ["W"] = {["Älterer Name"] = {["i"]={[2840]=3,},["r"]=1796942272,},},
                    ["G"] = {["private"] = "ignore",},
                },
                ["news"] = {{["x"] = "ignore",},},
            },
            ["Example Guild-Other-REALM2"] = {["seen"] = 1796942272,["levels"] = {["Other Character"] = 60,},},
        },
    }
    """);
    var data=GinviteImporter.Read(path,"Example Guild","Forever") ?? throw new Exception("No matching guild");
    if(data.characters.Count!=2 || data.characters.Single(x=>x.name=="Älterer Name").role!="TH" || data.characters.Single(x=>x.name=="Second Character").level!=42)throw new Exception("Unexpected data");
    if(GinviteImporter.Read(path,"Example Guild","UNKNOWN") is not null)throw new Exception("Wrong realm accepted");
    if(data.characters.Single(x=>x.name=="Älterer Name").main!="Second Character")throw new Exception("Main link missing");
    var crafter=data.crafters.Single();
    if(crafter.name!="Älterer Name"||crafter.professions.Count!=2)throw new Exception("Missing profession data");
    var mining=crafter.professions.Single(p=>p.professionId==186);
    if(mining.recipes.Count!=1||mining.recipes[0].spellId!=2657||mining.recipes[0].itemId!=2840)throw new Exception("Base36 decoding/dedup failed");
    var ench=crafter.professions.Single(p=>p.professionId==333);
    if(ench.recipes.Count!=1||ench.recipes[0].spellId!=7418||ench.recipes[0].itemId!=0)throw new Exception("Enchant decoding failed");
    if(data.guildViews is not null)throw new Exception("Additional views must be opt-in");
    var extended=GinviteImporter.Read(path,"Example Guild","Forever",true)??throw new Exception("No matching guild");
    if(extended.guildViews is null)throw new Exception("Missing extended data");
    if(!extended.guildViews.Keys.ToHashSet().SetEquals(new[]{"community","groups","loot","wishlist"}))throw new Exception("Unexpected or retired guild views exported");
    // Timestamps in this fixture may be in the future on a developer machine.
    if(DateTimeOffset.UtcNow.ToUnixTimeSeconds()+86400>=1796942272){
        if(extended.guildViews["loot"].Single().itemId!=2840||extended.guildViews["wishlist"].Single().character!="Älterer Name")throw new Exception("Extended view decoding failed");
    }
    var json=System.Text.Json.JsonSerializer.Serialize(data);
    if(json.Contains("ignore")||json.Contains("Other Character"))throw new Exception("Unscoped or private data");
    File.WriteAllText(path, """
    GinviteGuildOSDB = {["guilds"]={
        ["Example Guild-CAMWOWEU5PvE"]={["seen"]=1796942272,["levels"]={["EU PvE"]=60}},
        ["Example Guild-CAMWOWEU1RPPVP"]={["seen"]=1796942272,["levels"]={["EU RP PvP"]=60}},
        ["Example Guild-CAMWOWUS1PvE"]={["seen"]=1796942272,["levels"]={["US PvE"]=60}},
    }}
    """);
    var scoped=GinviteImporter.Read(path,"Example Guild","Forever:EU:PvE:Alliance");
    if(scoped?.characters.Single().name!="EU PvE")throw new Exception("EU PvE scope mismatch");
    if(GinviteImporter.Read(path,"Example Guild","Forever:EU:RP-PvP:Alliance")?.characters.Single().name!="EU RP PvP")throw new Exception("RP-PvP scope mismatch");
    if(GinviteImporter.Read(path,"Example Guild","Forever:EU:PvP:Alliance") is not null)throw new Exception("Other ruleset accepted");
    if(GinviteImporter.Read(path,"Example Guild","Forever:US:PvE:Alliance")?.characters.Single().name!="US PvE")throw new Exception("US scope mismatch");
    File.WriteAllText(path,"GinviteGuildOSDB = { [\"x\"] = os.execute(\"bad\"), }");
    bool rejected=false;
    try{SavedVariablesReader.Read(path);}catch(FormatException){rejected=true;}
    if(!rejected)throw new Exception("Lua expression accepted");
    string cache=path+".history";
    try{
        string key=SyncHistory.Id("encrypted-test-key");
        var entry=new SyncHistoryEntry("Test Guild","EU · PvE",new DateTime(2026,12,12,8,0,0),null,2,7,"Ginvite: aktiv");
        SyncHistory.Write(cache,new(){[key]=entry});
        if(SyncHistory.Read(cache)[key]!=entry)throw new Exception("Sync history round trip failed");
        if(File.ReadAllText(cache).Contains("encrypted-test-key"))throw new Exception("Key leaked into history");
        File.WriteAllText(cache,"invalid");
        if(SyncHistory.Read(cache).Count!=0)throw new Exception("Invalid cache not ignored");
    }finally{File.Delete(cache);File.Delete(cache+".tmp");}
    Console.WriteLine("Ginvite importer and sync history tests passed.");
} finally { File.Delete(path); }

// Cryptographic signature fixtures are generated locally and discarded.
using(var rsa=System.Security.Cryptography.RSA.Create(2048)){
    string pem=rsa.ExportSubjectPublicKeyInfoPem(),tag="auto-123-"+new string('a',40),hash=new string('b',64);
    byte[] sig=rsa.SignData(UpdateSignature.Manifest("Guildwatch_Sync",tag,"Guildsync.exe",hash),System.Security.Cryptography.HashAlgorithmName.SHA256,System.Security.Cryptography.RSASignaturePadding.Pkcs1);
    UpdateSignature.Verify(pem,"Guildwatch_Sync",tag,"Guildsync.exe",hash,sig);
    void Reject(Action action){try{action();}catch(System.IO.IOException){return;}catch(System.Security.Cryptography.CryptographicException){return;}throw new Exception("Invalid update signature accepted");}
    Reject(()=>UpdateSignature.Verify(pem,"Guildwatch_Sync",tag,"Guildsync.exe",new string('c',64),sig));
    Reject(()=>UpdateSignature.Verify(pem,"Guildwatch_Sync","auto-124-"+new string('a',40),"Guildsync.exe",hash,sig));
    Reject(()=>UpdateSignature.Verify(pem,"Guildwatch_Addon",tag,"Guildsync.zip",hash,sig));
    Reject(()=>UpdateSignature.Verify(pem,"Guildwatch_Sync",tag,"Guildsync.exe",hash,new byte[256]));
    using var other=System.Security.Cryptography.RSA.Create(2048);
    Reject(()=>UpdateSignature.Verify(other.ExportSubjectPublicKeyInfoPem(),"Guildwatch_Sync",tag,"Guildsync.exe",hash,sig));
}
