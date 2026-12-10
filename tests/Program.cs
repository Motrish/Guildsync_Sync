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
                    ["K"] = {["Älterer Name"] = {["t"] = 1796942272, ["p"] = {
                        {["l"]=186,["s"]=300,["m"]=300,["n"]="Mining",["i"]="21t:26w,21t:26w",},
                        {["l"]=333,["s"]=300,["m"]=300,["n"]="Enchanting",["e"]="5q2,5q2",},
                    },},},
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
    var crafter=data.crafters.Single();
    if(crafter.name!="Älterer Name"||crafter.professions.Count!=2)throw new Exception("Missing profession data");
    var mining=crafter.professions.Single(p=>p.professionId==186);
    if(mining.recipes.Count!=1||mining.recipes[0].spellId!=2657||mining.recipes[0].itemId!=2840)throw new Exception("Base36 decoding/dedup failed");
    var ench=crafter.professions.Single(p=>p.professionId==333);
    if(ench.recipes.Count!=1||ench.recipes[0].spellId!=7418||ench.recipes[0].itemId!=0)throw new Exception("Enchant decoding failed");
    var json=System.Text.Json.JsonSerializer.Serialize(data);
    if(json.Contains("ignore")||json.Contains("Other Character"))throw new Exception("Unscoped or private data");
    File.WriteAllText(path,"GinviteGuildOSDB = { [\"x\"] = os.execute(\"bad\"), }");
    bool rejected=false;
    try{SavedVariablesReader.Read(path);}catch(FormatException){rejected=true;}
    if(!rejected)throw new Exception("Lua expression accepted");
    Console.WriteLine("Ginvite importer tests passed.");
} finally { File.Delete(path); }
