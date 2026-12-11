using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Guildsync;

sealed partial class MainForm
{
    sealed class Connection
    {
        public string Name="", Realm="", Identity="", Status="Noch nicht geprüft", Detail="", Ginvite="";
        public bool Healthy, GinviteError;
        public DateTime? LastSync, LastGinvite;
        public int Events, Participants;
        public Dictionary<string,string> Uploaded=new(StringComparer.OrdinalIgnoreCase);
    }
    readonly Dictionary<string,Connection> connections=new(StringComparer.Ordinal);
    readonly List<string> pendingKeys=new();
    Connection? activeConnection;
    readonly ListBox keyList=new();
    readonly Label settingsMessage=new(), overview=new();
    readonly FlowLayoutPanel cards=new();
    readonly Panel pages=new();
    readonly List<Panel> views=new();
    readonly List<Button> tabs=new();
    Icon? brandIcon;
    bool dialogOpen;
    int selectedTab;
    static readonly Color Muted=Color.FromArgb(158,176,195);
    static IEnumerable<string> ConfiguredKeys(Config c)=>
        new[]{c.ProtectedKey}.Concat(c.AdditionalKeys??Array.Empty<string>()).Where(k=>!string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal);
    static Label LabelFor(string text,int size=10,bool bold=false,Color? color=null)=>new()
    {Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color??Fore,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=new Padding(0,2,0,2)};
    Button Action(string text,bool primary=false)
    {
        var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?Gold:PanelColor,ForeColor=primary?Bg:Fore,Cursor=Cursors.Hand,Margin=new Padding(0,3,0,3),Font=new Font("Segoe UI Semibold",10)};
        b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(245,209,124):Color.FromArgb(36,59,84);return b;
    }
    static void AddRow(TableLayoutPanel layout,Control control,int height)
    {
        int row=layout.RowCount++;layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));control.Dock=DockStyle.Fill;layout.Controls.Add(control,0,row);
    }
    TableLayoutPanel Page()
    {
        var view=new Panel{Dock=DockStyle.Fill,Visible=false,AutoScroll=true,BackColor=Bg};
        var table=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,RowCount=0,Padding=new Padding(14,8,14,10),BackColor=Bg};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));view.Controls.Add(table);pages.Controls.Add(view);views.Add(view);return table;
    }
    void SelectTab(int index)
    {
        selectedTab=index;
        for(int i=0;i<views.Count;i++){views[i].Visible=i==index;tabs[i].BackColor=i==index?PanelColor:Bg;tabs[i].ForeColor=i==index?Gold:Muted;}
        views[index].BringToFront();
        if(index==0)RefreshGuildCards();
    }
    void BuildPopup()
    {
        Text="Guildwatch";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;BackColor=Bg;ForeColor=Fore;Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(408,570);
        var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=0,Padding=new Padding(1),BackColor=Bg};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(shell);
        shell.Paint+=(_,e)=>{using var p=new Pen(Color.FromArgb(61,82,104));e.Graphics.DrawRectangle(p,0,0,shell.Width-1,shell.Height-1);};
        var header=new TableLayoutPanel{ColumnCount=3,RowCount=1,Padding=new Padding(12,5,8,3),Margin=Padding.Empty,BackColor=PanelColor};
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,49));header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,35));
        var emblem=new PictureBox{Dock=DockStyle.Fill,Margin=new Padding(0,3,5,3),SizeMode=PictureBoxSizeMode.Zoom,Image=DrawShield(96)};
        header.Controls.Add(emblem,0,0);var brand=LabelFor("Guildwatch",20,true,Gold);brand.Dock=DockStyle.Fill;header.Controls.Add(brand,1,0);
        var close=Action("×");close.Dock=DockStyle.Fill;close.AccessibleName="Popup schließen";close.Click+=(_,_)=>Hide();header.Controls.Add(close,2,0);AddRow(shell,header,67);
        var nav=new TableLayoutPanel{ColumnCount=4,RowCount=1,Margin=new Padding(6,3,6,0)};
        foreach(var name in new[]{"Übersicht","Gilden","Addon","System"})
        {
            int index=tabs.Count;nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));var b=Action(name);b.Dock=DockStyle.Fill;b.Margin=new Padding(2);b.Click+=(_,_)=>SelectTab(index);tabs.Add(b);nav.Controls.Add(b,index,0);
        }
        AddRow(shell,nav,42);
        int pageRow=shell.RowCount++;shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));pages.Dock=DockStyle.Fill;pages.Margin=Padding.Empty;shell.Controls.Add(pages,0,pageRow);
        var home=Page();
        overview.Font=new Font("Segoe UI",13,FontStyle.Bold);overview.ForeColor=Gold;overview.TextAlign=ContentAlignment.MiddleLeft;AddRow(home,overview,36);
        var hint=LabelFor("Automatische Synchronisation · alle 15 Sekunden",9,false,Muted);AddRow(home,hint,26);
        AddRow(home,LabelFor("VERBUNDENE GILDEN",9,true,Muted),28);
        cards.FlowDirection=FlowDirection.TopDown;cards.WrapContents=false;cards.AutoScroll=true;cards.BackColor=Bg;cards.Margin=Padding.Empty;
        cards.Resize+=(_,_)=>ResizeCards();AddRow(home,cards,238);
        sync=Action("Jetzt synchronisieren",true);sync.Click+=async(_,_)=>await Sync(true);AddRow(home,sync,42);
        var website=Action("Guildwatch im Browser öffnen");website.Click+=(_,_)=>Open(Server);AddRow(home,website,38);

        var guildPage=Page();
        AddRow(guildPage,LabelFor("Gildenverbindungen",16,true),38);
        AddRow(guildPage,LabelFor("Upload-Keys werden lokal verschlüsselt gespeichert.",9,false,Muted),30);
        keyList.BackColor=PanelColor;keyList.ForeColor=Fore;keyList.BorderStyle=BorderStyle.None;AddRow(guildPage,keyList,112);
        token.UseSystemPasswordChar=true;token.PlaceholderText="gsu_ Upload-Key";StyleInput(token);AddRow(guildPage,token,32);
        var keyActions=new TableLayoutPanel{ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        keyActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));keyActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        var add=Action("Hinzufügen");add.Dock=DockStyle.Fill;add.Click+=(_,_)=>{try{AddPendingKey();settingsMessage.Text="Zum Übernehmen speichern.";}catch(Exception ex){settingsMessage.Text=ex.Message;}};keyActions.Controls.Add(add,0,0);
        var remove=Action("Entfernen");remove.Dock=DockStyle.Fill;remove.Click+=(_,_)=>{if(keyList.SelectedIndex>=0){pendingKeys.RemoveAt(keyList.SelectedIndex);RefreshKeyList();settingsMessage.Text="Zum Übernehmen speichern.";}};keyActions.Controls.Add(remove,1,0);AddRow(guildPage,keyActions,42);
        AddRow(guildPage,LabelFor("Jede Gilde benötigt einen eigenen Schlüssel.",9,false,Muted),32);
        save=Action("Verbindungen & Einstellungen speichern",true);save.Click+=async(_,_)=>{if(Save()){settingsMessage.Text="Gespeichert";await Sync(true);await CheckUpdates(false);}};AddRow(guildPage,save,43);
        settingsMessage.ForeColor=Gold;AddRow(guildPage,settingsMessage,66);

        var addonPage=Page();AddRow(addonPage,LabelFor("WoW & Addon",16,true),38);
        AddRow(addonPage,LabelFor("INSTALLATIONSORDNER",9,true,Muted),27);
        var pathRow=new TableLayoutPanel{ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,40));StyleInput(path);path.Dock=DockStyle.Fill;pathRow.Controls.Add(path,0,0);
        var browse=Action("…");browse.Dock=DockStyle.Fill;browse.Click+=(_,_)=>{dialogOpen=true;try{using var dlg=new FolderBrowserDialog{Description="WoW _forever_ Ordner auswählen",SelectedPath=Directory.Exists(path.Text)?path.Text:""};if(dlg.ShowDialog(this)==DialogResult.OK)path.Text=dlg.SelectedPath;}finally{dialogOpen=false;}};pathRow.Controls.Add(browse,1,0);AddRow(addonPage,pathRow,34);
        StyleCheck(ginvite,"Ginvite: Charaktere, Berufe und Rezepte");AddRow(addonPage,ginvite,40);
        StyleCheck(guildViews,"Ginvite: News, Gruppen, Loot, Erfolge und Wunschlisten");AddRow(addonPage,guildViews,48);
        StyleCheck(autoAddon,"Addon automatisch aktualisieren");AddRow(addonPage,autoAddon,36);
        addon.ForeColor=Muted;AddRow(addonPage,addon,50);
        install=Action("Addon installieren / aktualisieren");install.Click+=async(_,_)=>await InstallAddon();AddRow(addonPage,install,42);
        var addonSave=Action("Einstellungen speichern",true);addonSave.Click+=(_,_)=>{if(Save())SelectTab(0);else SelectTab(1);};AddRow(addonPage,addonSave,42);

        var system=Page();AddRow(system,LabelFor("System & Updates",16,true),38);
        StyleCheck(startup,"Mit Windows starten");AddRow(system,startup,36);
        StyleCheck(autoClient,"Desktop-App automatisch aktualisieren");AddRow(system,autoClient,40);
        updateState.ForeColor=Muted;updateState.Text="Updates: noch nicht geprüft";AddRow(system,updateState,60);
        var check=Action("Nach Updates suchen");check.Click+=async(_,_)=>await CheckUpdates(true);AddRow(system,check,42);
        var sysSave=Action("Einstellungen speichern",true);sysSave.Click+=(_,_)=>{if(Save())SelectTab(0);else SelectTab(1);};AddRow(system,sysSave,42);
        AddRow(system,LabelFor("Version "+Application.ProductVersion.Split('+')[0]+" · Build "+AutoUpdater.Build,9,false,Muted),30);
        var releases=Action("GitHub-Releases");releases.Click+=(_,_)=>Open("https://github.com/Motrish/Guildwatch_Sync/releases");AddRow(system,releases,38);
        var quit=Action("Guildwatch beenden");quit.Click+=(_,_)=>{closing=true;Close();};AddRow(system,quit,38);

        using(var bitmap=DrawShield(32)){IntPtr handle=bitmap.GetHicon();try{using var temporary=Icon.FromHandle(handle);brandIcon=(Icon)temporary.Clone();}finally{DestroyIcon(handle);}}
        Icon=brandIcon;
        var menu=new ContextMenuStrip();menu.Items.Add("Öffnen",null,(_,_)=>ShowWindow());menu.Items.Add("Synchronisieren",null,async(_,_)=>await Sync(true));menu.Items.Add("Beenden",null,(_,_)=>{closing=true;Close();});
        notify=new NotifyIcon{Icon=brandIcon,Text="Guildwatch",ContextMenuStrip=menu,Visible=true};
        notify.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left){ShowWindow();}};
        Deactivate+=(_,_)=>{if(!dialogOpen&&!closing&&Visible)Hide();};
        FormClosing+=(_,e)=>{if(!closing&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
        FormClosed+=(_,_)=>{timer.Stop();notify.Visible=false;notify.Dispose();http.Dispose();github.Dispose();brandIcon?.Dispose();emblem.Image?.Dispose();};
        KeyPreview=true;KeyDown+=(_,e)=>{if(e.KeyCode==KeysEscape()){e.Handled=true;Hide();}};
        SelectTab(0);
    }
    static System.Windows.Forms.Keys KeysEscape()=>System.Windows.Forms.Keys.Escape;
    static void StyleInput(TextBox t){t.BackColor=PanelColor;t.ForeColor=Fore;t.BorderStyle=BorderStyle.FixedSingle;}
    static void StyleCheck(CheckBox c,string text){c.Text=text;c.ForeColor=Fore;c.FlatStyle=FlatStyle.Flat;c.AutoSize=false;}
    void ShowWindow()
    {
        var screen=Screen.FromPoint(Cursor.Position);var area=screen.WorkingArea;var bounds=screen.Bounds;
        int x=area.Right-Width-10,y=area.Bottom-Height-10;
        if(area.Top>bounds.Top)y=area.Top+10;
        if(area.Left>bounds.Left)x=area.Left+10;
        if(area.Width<Width)x=area.Left;if(area.Height<Height)y=area.Top;
        Location=new Point(Math.Clamp(x,area.Left,Math.Max(area.Left,area.Right-Width)),Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-Height)));
        SelectTab(ConfiguredKeys(config).Any()?0:1);Show();WindowState=FormWindowState.Normal;Activate();
    }
    void AddPendingKey()
    {
        string key=token.Text.Trim();
        if(!key.StartsWith("gsu_",StringComparison.Ordinal)||key.Length<30)throw new IOException("Gültigen Upload-Key (gsu_) eingeben.");
        if(!pendingKeys.Any(k=>Unprotect(k)==key))pendingKeys.Add(Protect(key));
        token.Clear();RefreshKeyList();
    }
    void RefreshKeyList()
    {
        int selected=keyList.SelectedIndex;keyList.Items.Clear();
        for(int i=0;i<pendingKeys.Count;i++){
            string key=pendingKeys[i];string name=connections.TryGetValue(key,out var c)&&c.Name.Length>0?c.Name:"Gildenverbindung "+(i+1);
            keyList.Items.Add(name+"  ·  Schlüssel geschützt");
        }
        if(selected>=0&&selected<keyList.Items.Count)keyList.SelectedIndex=selected;
    }
    void ResizeCards(){foreach(Control card in cards.Controls)card.Width=Math.Max(100,cards.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);}
    void RefreshGuildCards()
    {
        var keys=ConfiguredKeys(config).ToArray();
        foreach(var key in connections.Keys.Where(k=>!keys.Contains(k)).ToArray())connections.Remove(key);
        var current=keys.Select(k=>connections.TryGetValue(k,out var c)?c:null).ToArray();
        var last=current.Select(c=>c?.LastSync).Concat(current.Select(c=>c?.LastGinvite)).Max();
        overview.Text=last.HasValue?"Letzter Sync · "+last.Value.ToString("dd.MM. HH:mm"):"Letzter Sync · noch keiner";
        overview.ForeColor=current.Any(c=>c!=null&&(!c.Healthy||c.GinviteError))?Gold:Color.LightGreen;
        cards.SuspendLayout();
        while(cards.Controls.Count>0)cards.Controls[0].Dispose();
        if(keys.Length==0){var empty=LabelFor("Noch keine Gilde verbunden. Im Tab Gilden einen Upload-Key hinzufügen.",10,false,Muted);empty.Height=80;cards.Controls.Add(empty);}
        for(int i=0;i<keys.Length;i++){
            var c=current[i];var tile=new TableLayoutPanel{ColumnCount=1,RowCount=0,Height=130,BackColor=PanelColor,Padding=new Padding(10,4,10,4),Margin=new Padding(0,0,0,8)};
            tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            AddRow(tile,LabelFor(c?.Name is {Length:>0}?c.Name:"Gildenverbindung "+(i+1),12,true,Gold),25);
            AddRow(tile,LabelFor(c?.Realm is {Length:>0}?c.Realm:"Realm noch nicht erkannt",9,false,Muted),20);
            AddRow(tile,LabelFor(c==null?"○  Noch nicht geprüft":(c.Healthy?"●  ":"○  ")+c.Status,10,true,c?.Healthy==true?Color.LightGreen:Gold),22);
            AddRow(tile,LabelFor(c?.LastSync is DateTime time?$"{c.Events} Termine · {c.Participants} Teilnehmereinträge · {time:HH:mm}":c?.Detail??"Warte auf erste Prüfung",9,false,Fore),24);
            AddRow(tile,LabelFor(c?.Ginvite is {Length:>0}?c.Ginvite:"",9,false,c?.GinviteError==true?Gold:Muted),24);
            cards.Controls.Add(tile);
        }
        ResizeCards();cards.ResumeLayout();RefreshKeyList();
    }
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr hIcon);
    static Bitmap DrawShield(int size)
    {
        var bitmap=new Bitmap(size,size);using var g=Graphics.FromImage(bitmap);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/128f,size/128f);
        using var outer=new SolidBrush(Color.FromArgb(174,190,207));using var inner=new SolidBrush(Color.FromArgb(14,35,61));using var gold=new SolidBrush(Gold);using var white=new Pen(Fore,7);
        g.FillPolygon(outer,new Point[]{new(64,5),new(113,28),new(110,65),new(95,94),new(64,123),new(33,94),new(18,65),new(15,28)});
        g.FillPolygon(inner,new Point[]{new(64,15),new(104,35),new(101,65),new(87,90),new(64,112),new(41,90),new(27,65),new(24,35)});
        g.DrawBezier(white,27,69,50,45,78,45,101,69);g.DrawBezier(white,35,75,53,92,75,92,93,75);
        g.FillEllipse(gold,50,55,28,28);g.FillPolygon(inner,new Point[]{new(64,57),new(68,65),new(76,69),new(68,73),new(64,81),new(60,73),new(52,69),new(60,65)});
        return bitmap;
    }
}
