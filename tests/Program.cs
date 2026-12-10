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
                    ["M"] = {["Älterer Name"] = {["ro"] = "TH",["sp"] = "Protection",["m"] = "ignore",},},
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
    var json=System.Text.Json.JsonSerializer.Serialize(data);
    if(json.Contains("ignore")||json.Contains("Other Character"))throw new Exception("Unscoped or private data");
    File.WriteAllText(path,"GinviteGuildOSDB = { [\"x\"] = os.execute(\"bad\"), }");
    bool rejected=false;
    try{SavedVariablesReader.Read(path);}catch(FormatException){rejected=true;}
    if(!rejected)throw new Exception("Lua expression accepted");
    Console.WriteLine("Ginvite importer tests passed.");
} finally { File.Delete(path); }
