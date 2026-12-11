using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Guildsync;

// Parses the restricted SavedVariables data grammar, not executable Lua.
// Unsupported expressions fail closed; raw files are never sent to the server.
internal sealed class SavedVariablesReader
{
    readonly string text;
    int pos, entries;
    SavedVariablesReader(string text) { this.text=text; }
    public static Dictionary<string,object?> Read(string path)
    {
        if(new FileInfo(path).Length>20*1024*1024)throw new IOException("Ginvite-Datei zu groß.");
        var p=new SavedVariablesReader(File.ReadAllText(path,Encoding.UTF8));
        if(p.Identifier()!="GinviteGuildOSDB")throw new FormatException("Unbekannte Ginvite-Datenstruktur.");
        p.Take('=');
        var root=p.Table(0);
        p.Space();
        if(p.pos!=p.text.Length)throw new FormatException("Unerwartete Daten nach Ginvite-Tabelle.");
        return root;
    }
    void Space()
    {
        while(pos<text.Length){
            if(char.IsWhiteSpace(text[pos])||text[pos]=='\uFEFF'){pos++;continue;}
            if(pos+1<text.Length&&text[pos]=='-'&&text[pos+1]=='-'){
                pos+=2;while(pos<text.Length&&text[pos]!='\n')pos++;continue;
            }
            break;
        }
    }
    char Peek(){Space();return pos<text.Length?text[pos]:'\0';}
    bool Eat(char ch){if(Peek()!=ch)return false;pos++;return true;}
    void Take(char ch){if(!Eat(ch))throw new FormatException("Ungültige Lua-Tabelle bei Position "+pos);}
    string Identifier()
    {
        Space();int start=pos;
        if(pos>=text.Length||!(char.IsLetter(text[pos])||text[pos]=='_'))throw new FormatException("Lua-Bezeichner erwartet.");
        while(pos<text.Length&&(char.IsLetterOrDigit(text[pos])||text[pos]=='_'))pos++;
        return text[start..pos];
    }
    string StringValue()
    {
        Space();char quote=text[pos++];var b=new StringBuilder();
        while(pos<text.Length){
            char c=text[pos++];if(c==quote)return b.ToString();
            if(c!='\\'){b.Append(c);continue;}
            if(pos>=text.Length)break;c=text[pos++];
            if(c is >= '0' and <= '9'){
                int n=c-'0';for(int i=0;i<2&&pos<text.Length&&text[pos] is >= '0' and <= '9';i++)n=n*10+text[pos++]-'0';
                if(n>255)throw new FormatException("Ungültiges Lua-Escape.");b.Append((char)n);
            }else b.Append(c switch {'n'=>'\n','r'=>'\r','t'=>'\t','a'=>'\a','b'=>'\b','f'=>'\f','v'=>'\v','\\'=>'\\','"'=>'"','\''=>'\'','\n'=>'\n',_=>throw new FormatException("Unbekanntes Lua-Escape.")});
        }
        throw new FormatException("Unvollständige Lua-Zeichenfolge.");
    }
    object? Value(int depth)
    {
        char c=Peek();
        if(c=='{')return Table(depth);
        if(c=='"'||c=='\'')return StringValue();
        if(c=='-'||c=='+'||char.IsDigit(c)){
            int start=pos;
            while(pos<text.Length&&("0123456789.eE+-".Contains(text[pos])))pos++;
            string s=text[start..pos];
            if(long.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out long n))return n;
            if(double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d))return d;
            throw new FormatException("Ungültige Lua-Zahl.");
        }
        return Identifier() switch {"true"=>true,"false"=>false,"nil"=>null,_=>throw new FormatException("Lua-Ausdrücke werden nicht unterstützt.")};
    }
    Dictionary<string,object?> Table(int depth)
    {
        if(depth>32)throw new FormatException("Lua-Tabelle zu tief.");
        Take('{');var result=new Dictionary<string,object?>(StringComparer.Ordinal);int index=0;
        while(!Eat('}')){
            if(++entries>800000)throw new FormatException("Zu viele Lua-Einträge.");
            string key;object? value;
            if(Eat('[')){var k=Value(depth+1);key=k switch {string s=>s,long n=>n.ToString(CultureInfo.InvariantCulture),_=>throw new FormatException("Ungültiger Lua-Schlüssel.")};Take(']');Take('=');value=Value(depth+1);}
            else {
                int start=pos;char ch=Peek();start=pos;
                if(char.IsLetter(ch)||ch=='_'){
                    string id=Identifier();
                    if(Eat('=')){key=id;value=Value(depth+1);}
                    else{pos=start;key=(++index).ToString(CultureInfo.InvariantCulture);value=Value(depth+1);}
                }else{key=(++index).ToString(CultureInfo.InvariantCulture);value=Value(depth+1);}
            }
            if(!result.TryAdd(key,value))throw new FormatException("Doppelter Lua-Schlüssel.");
            if(!Eat(',')&&!Eat(';')&&Peek()!='}')throw new FormatException("Lua-Trennzeichen fehlt.");
        }
        return result;
    }
}

internal sealed record KnownCharacter(string name,int? level,string role,string specialization,string main="",string classToken="");
internal sealed record KnownRecipe(int spellId,int itemId);
internal sealed record KnownProfession(int professionId,string name,int skill,int maxSkill,List<KnownRecipe> recipes);
internal sealed record Crafter(string name,long updatedAt,List<KnownProfession> professions);
internal sealed record GuildViewRow(string title,string character,string detail,long timestamp,int itemId=0,string classToken="",long value=0);
internal sealed record GinviteSnapshot(int schemaVersion,string guild,string realm,long exportedAt,List<KnownCharacter> characters,List<Crafter> crafters,Dictionary<string,List<GuildViewRow>>? guildViews=null);
internal static class GinviteImporter
{
    static Dictionary<string,object?> Child(Dictionary<string,object?> d,string k)=>d.TryGetValue(k,out var v)&&v is Dictionary<string,object?> map?map:new();
    static string Str(Dictionary<string,object?> d,string k)=>d.TryGetValue(k,out var v)&&v is string s?s:"";
    static long Num(Dictionary<string,object?> d,string k)=>d.TryGetValue(k,out var v)&&v is long n?n:0;
    // Ginvite records.K stores p[].i as comma-separated base36 spell:item pairs.
    static int Decode36(string s)
    {
        if(s.Length is <1 or >7)throw new FormatException("Invalid recipe ID");
        long value=0;
        foreach(char ch in s.ToLowerInvariant()){
            int d=ch is >= '0' and <= '9'?ch-'0':ch is >= 'a' and <= 'z'?ch-'a'+10:-1;
            if(d<0)throw new FormatException("Invalid base36 recipe ID");
            value=value*36+d;
            if(value>int.MaxValue)throw new FormatException("Recipe ID too large");
        }
        return (int)value;
    }
    static List<Crafter> ReadCrafters(Dictionary<string,object?> records)
    {
        var result=new List<Crafter>();
        foreach(var entry in Child(records,"K")){
            string name=entry.Key;
            if(string.IsNullOrWhiteSpace(name)||name.Length>200||name.Any(char.IsControl)||entry.Value is not Dictionary<string,object?> rec)continue;
            long stamp=Num(rec,"t");if(stamp<=0)continue;
            var profs=new List<KnownProfession>();
            foreach(var value in Child(rec,"p").Values){
                if(value is not Dictionary<string,object?> p)continue;
                long id=Num(p,"l"),skill=Num(p,"s"),max=Num(p,"m");string label=Str(p,"n");
                if(id is <1 or >100000||skill is <0 or >10000||max is <0 or >10000||label.Length>100||label.Any(char.IsControl))continue;
                var recipes=new HashSet<KnownRecipe>();
                foreach(string pair in Str(p,"i").Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    var parts=pair.Split(':');
                    if(parts.Length!=2)continue;
                    try{int spell=Decode36(parts[0]),item=Decode36(parts[1]);if(spell>0)recipes.Add(new(spell,item));}catch(FormatException){}
                }
                // Enchanting also stores spells without a crafted item in p[].e.
                foreach(string encoded in Str(p,"e").Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    try{int spell=Decode36(encoded);if(spell>0&&!recipes.Any(r=>r.spellId==spell))recipes.Add(new(spell,0));}catch(FormatException){}
                }
                profs.Add(new((int)id,label,(int)skill,(int)max,recipes.OrderBy(x=>x.spellId).ThenBy(x=>x.itemId).ToList()));
            }
            if(profs.Count>0)result.Add(new(name,stamp,profs));
        }
        return result.OrderBy(x=>x.name,StringComparer.OrdinalIgnoreCase).ToList();
    }
    static string Safe(string s,int max=200)=>new string(s.Where(ch=>!char.IsControl(ch)).Take(max).ToArray());
    static int Item(long n)=>n is >0 and <=2147483647?(int)n:0;
    static Dictionary<string,List<GuildViewRow>> ReadViews(Dictionary<string,object?> data)
    {
        var records=Child(data,"records");
        var result=new Dictionary<string,List<GuildViewRow>>();
        void Put(string module,IEnumerable<GuildViewRow> values)=>result[module]=values.Where(v=>v.timestamp>=0&&v.timestamp<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+86400&&v.title.Length>0).OrderByDescending(v=>v.timestamp).Take(2000).ToList();
        var news=Child(data,"news").Values.OfType<Dictionary<string,object?>>();
        Put("community",news.Select(n=>new GuildViewRow(Safe(Str(n,"i")), "",Safe(Str(n,"x"),500),Num(n,"t"))));
        Put("onboarding",Child(data,"joined").Where(k=>k.Value is long).Select(k=>new GuildViewRow("Beitritt erfasst",Safe(k.Key),"",(long)k.Value!)));
        var achievements=Child(records,"H").Values.OfType<Dictionary<string,object?>>().Select(v=>{
            string code=Safe(Str(v,"k"));string label=Safe(Str(v,"n"));
            return new GuildViewRow(label.Length>0?label:code,Safe(Str(v,"p")),code,Num(v,"t"));
        });
        Put("achievements",achievements);
        Put("groups",Child(records,"P").Values.OfType<Dictionary<string,object?>>().Select(v=>new GuildViewRow("Gruppe: "+Safe(Str(v,"k"),80),Safe(Str(v,"l")),Safe(Str(v,"no"),500)+(Num(v,"fin")>0?" · abgeschlossen":" · Status nicht bestätigt"),Num(v,"s"),0,"",Num(v,"ii"))));
        Put("loot",Child(records,"L").Values.OfType<Dictionary<string,object?>>().Where(v=>Item(Num(v,"i"))>0).Select(v=>new GuildViewRow("Loot",Safe(Str(v,"p")),"",Num(v,"t"),Item(Num(v,"i")),Safe(Str(v,"cl"),32),Num(v,"q"))));
        var wish=new List<GuildViewRow>();
        foreach(var entry in Child(records,"W")){
            if(entry.Value is not Dictionary<string,object?> w)continue;
            foreach(var pair in Child(w,"i")){
                if(!int.TryParse(pair.Key,out int id)||id<=0)continue;
                wish.Add(new("Wunschitem",Safe(entry.Key),"",Num(w,"r"),id));
            }
        }
        Put("wishlist",wish);
        // Only explicit public guild metadata; no raw records, profile, bank or chat.
        var members=Child(records,"M");
        var classes=Child(records,"L").Values.OfType<Dictionary<string,object?>>().Where(v=>Str(v,"cl").Length>0&&Str(v,"p").Length>0).GroupBy(v=>Str(v,"p"),StringComparer.OrdinalIgnoreCase).ToDictionary(v=>v.Key,v=>Str(v.OrderByDescending(x=>Num(x,"t")).First(),"cl"),StringComparer.OrdinalIgnoreCase);
        var sightings=Child(records,"X").Values.OfType<Dictionary<string,object?>>().Where(v=>Str(v,"p").Length>0).GroupBy(v=>Str(v,"p"),StringComparer.OrdinalIgnoreCase).Select(v=>v.OrderByDescending(x=>Num(x,"t")).First());
        Put("members",sightings.Select(v=>new GuildViewRow("Zuletzt erfasst",Safe(Str(v,"p")),Safe(Str(v,"z")),Num(v,"t"),0,Safe(classes.GetValueOrDefault(Str(v,"p"),""),32),Num(v,"lv"))));
        return result;
    }
    internal static GinviteSnapshot? Read(string path,string guild,string realm,bool extraViews=false)
    {
        var root=SavedVariablesReader.Read(path);var guilds=Child(root,"guilds");
        var identity=realm.Split(':');
        bool Matches(string key)
        {
            if(identity.Length!=4||identity[0]!="Forever")
                return string.Equals(key,guild+"-"+realm,StringComparison.OrdinalIgnoreCase)||(realm.Equals("Forever",StringComparison.OrdinalIgnoreCase)&&key.LastIndexOf('-')>=0&&string.Equals(key[..key.LastIndexOf('-')],guild,StringComparison.OrdinalIgnoreCase));
            if(!key.StartsWith(guild+"-",StringComparison.OrdinalIgnoreCase))return false;
            string suffix=key[(guild.Length+1)..];
            if(suffix.Equals(realm,StringComparison.OrdinalIgnoreCase))return true;
            var m=System.Text.RegularExpressions.Regex.Match(suffix,@"^CAMWOW\s*(EU|US|KR|TW|CN)\d*(?:\s*Realm\s*\d+)?\s*(RPPVP|RPPVE|RP[- ]?PVP|RP[- ]?PVE|PVE|PVP|RP|Hardcore)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if(!m.Success)return false;
            string type=m.Groups[2].Value.Replace("-","").Replace(" ","").ToUpperInvariant();
            type=type switch {"RP" or "RPPVE"=>"RP-PvE","RPPVP"=>"RP-PvP","PVE"=>"PvE","PVP"=>"PvP","HARDCORE"=>"Hardcore",_=>""};
            return m.Groups[1].Value.Equals(identity[1],StringComparison.OrdinalIgnoreCase)&&type==identity[2];
        }
        var matches=guilds.Where(k=>k.Value is Dictionary<string,object?> && Matches(k.Key)).ToList();
        if(matches.Count!=1)return null; // No guessing or importing another guild.
        var data=(Dictionary<string,object?>)matches[0].Value!;
        long stamp=Num(data,"seen");if(stamp<=0)return null;
        var records=Child(data,"records");var levels=Child(data,"levels");var meta=Child(records,"M");var links=Child(records,"B");
        var classes=Child(records,"L").Values.OfType<Dictionary<string,object?>>().Where(v=>Str(v,"cl").Length>0&&Str(v,"p").Length>0).GroupBy(v=>Str(v,"p"),StringComparer.OrdinalIgnoreCase).ToDictionary(v=>v.Key,v=>Str(v.OrderByDescending(x=>Num(x,"t")).First(),"cl"),StringComparer.OrdinalIgnoreCase);
        var names=levels.Keys.Concat(meta.Keys).Concat(links.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase);
        var output=new List<KnownCharacter>();
        foreach(string name in names){
            if(string.IsNullOrWhiteSpace(name)||name.Length>200||name.Any(char.IsControl))continue;
            int? level=levels.TryGetValue(name,out var v)&&v is long n&&n is >=1 and <=100?(int)n:null;
            var m=Child(meta,name);string role=Str(m,"ro"),spec=Str(m,"sp");
            if(role.Length>3||role.Any(ch=>!"THD".Contains(ch)))role="";
            if(spec.Length>100||spec.Any(char.IsControl))spec="";
            var link=Child(links,name);
            // M is the self-reported member profile; B is the separate main-link record.
            string main=Str(m,"m");
            if(Num(link,"t")>Num(m,"r")&&link.ContainsKey("m"))main=Str(link,"m");
            if(main.Length>200||main.Any(char.IsControl)||main.Equals(name,StringComparison.OrdinalIgnoreCase))main="";
            string cls=classes.GetValueOrDefault(name,"").ToUpperInvariant();
            if(!new[]{"WARRIOR","PALADIN","HUNTER","ROGUE","PRIEST","SHAMAN","MAGE","WARLOCK","DRUID"}.Contains(cls))cls="";
            output.Add(new(name,level,role,spec,main,cls));
        }
        return output.Count is >0 and <=5000?new(1,guild,realm,stamp,output,ReadCrafters(Child(data,"records")),extraViews?ReadViews(data):null):null;
    }
}
