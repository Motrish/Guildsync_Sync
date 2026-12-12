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
    readonly Label settingsMessage=new(), overview=new(), statusTitle=new();
    readonly GlyphView statusIcon=new("check",SuccessColor);
    readonly FlowLayoutPanel cards=new();
    readonly Panel pages=new();
    readonly List<Panel> views=new();
    readonly List<ModernButton> tabs=new();
    Icon? brandIcon;
    bool dialogOpen;
    int selectedTab;
    static readonly Color Muted=Color.FromArgb(158,176,195), SuccessColor=Color.FromArgb(99,219,168), SelectedColor=Color.FromArgb(31,53,77), DividerColor=Color.FromArgb(46,66,87);
    static IEnumerable<string> ConfiguredKeys(Config c)=>
        new[]{c.ProtectedKey}.Concat(c.AdditionalKeys??Array.Empty<string>()).Where(k=>!string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal);
    static Label LabelFor(string text,int size=10,bool bold=false,Color? color=null)=>new()
    {Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color??Fore,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=new Padding(0,2,0,2)};
    ModernButton Action(string text,bool primary=false,string glyph="",bool stacked=false)
    {
        return new ModernButton(glyph,stacked){Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?Gold:PanelColor,ForeColor=primary?Bg:Fore,Cursor=Cursors.Hand,Margin=new Padding(0,3,0,3),Font=new Font("Segoe UI Semibold",10),Primary=primary};
    }
    static GraphicsPath Rounded(RectangleF r,float radius)
    {
        var p=new GraphicsPath();
        float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        if(d<=1){p.AddRectangle(r);return p;}
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    static int ScalePx(Control c,int px)=>Math.Max(1,(int)Math.Round(px*c.DeviceDpi/96f));
    static void Round(Control c,int radius)
    {
        void Apply(){if(c.Width<2||c.Height<2)return;using var p=Rounded(new RectangleF(0,0,c.Width,c.Height),ScalePx(c,radius));var old=c.Region;c.Region=new Region(p);old?.Dispose();}
        c.Resize+=(_,_)=>Apply();c.DpiChangedAfterParent+=(_,_)=>Apply();Apply();
    }
    static TableLayoutPanel Card(int padding=13)
    {
        var table=new TableLayoutPanel{ColumnCount=1,RowCount=0,BackColor=PanelColor,Padding=new Padding(padding),Margin=new Padding(0,0,0,8)};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Round(table,15);return table;
    }
    static Panel Rule()=>new(){Height=1,BackColor=DividerColor,Margin=new Padding(0,6,0,6)};
    static void DrawGlyph(Graphics g,string icon,RectangleF bounds,Color color)
    {
        var saved=g.Save();try{
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(bounds.X,bounds.Y);g.ScaleTransform(bounds.Width/24,bounds.Height/24);
            using var p=new Pen(color,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            void Line(float x,float y,float a,float b)=>g.DrawLine(p,x,y,a,b);
            void Poly(params PointF[] points)=>g.DrawLines(p,points);
            switch(icon){
                case "dashboard":
                    g.DrawRectangle(p,3,3,7,9);g.DrawRectangle(p,14,3,7,5);g.DrawRectangle(p,3,16,7,5);g.DrawRectangle(p,14,12,7,9);break;
                case "users":
                    g.DrawEllipse(p,5,3,7,7);g.DrawArc(p,2,12,13,11,190,160);g.DrawArc(p,13,4,7,7,-90,180);g.DrawArc(p,14,12,8,11,250,100);break;
                case "cube":
                    Poly(new(12,2),new(21,7),new(21,17),new(12,22),new(3,17),new(3,7),new(12,2));
                    Poly(new(3,7),new(12,12),new(21,7));Line(12,12,12,22);break;
                case "settings":
                    var teeth=new List<PointF>();for(int i=0;i<32;i++){double a=Math.PI*2*i/32-Math.PI/2;float r=i%4 is 0 or 3?8:10;teeth.Add(new PointF(12+r*(float)Math.Cos(a),12+r*(float)Math.Sin(a)));}g.DrawPolygon(p,teeth.ToArray());g.DrawEllipse(p,8.5f,8.5f,7,7);break;
                case "check":
                    g.DrawEllipse(p,3,3,18,18);Poly(new(7.5f,12),new(10.5f,15),new(16.5f,8.5f));break;
                case "alert":
                    g.DrawEllipse(p,3,3,18,18);Line(12,7,12,13);Line(12,16,12,16.3f);break;
                case "shield":
                    using(var shield=new GraphicsPath()){shield.AddLines(new PointF[]{new(12,2.5f),new(20,6),new(20,12)});shield.AddBezier(20,12,20,17,15,20,12,22);shield.AddBezier(12,22,9,20,4,17,4,12);shield.AddLines(new PointF[]{new(4,12),new(4,6),new(12,2.5f)});shield.CloseFigure();g.DrawPath(p,shield);}break;
                case "refresh":
                    g.DrawArc(p,4,4,16,16,205,145);g.DrawArc(p,4,4,16,16,25,145);
                    Poly(new(20,3),new(20,9),new(14,9));Poly(new(4,21),new(4,15),new(10,15));break;
                case "close":Line(6,6,18,18);Line(18,6,6,18);break;
                case "external":
                    Poly(new(13,4),new(20,4),new(20,11));Line(20,4,10,14);Poly(new(10,5),new(4,5),new(4,20),new(19,20),new(19,14));break;
            }
        }finally{g.Restore(saved);}
    }
    sealed class GlyphView : Control
    {
        string glyph;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string Glyph{get=>glyph;set{glyph=value;Invalidate();}}
        public GlyphView(string icon,Color color){glyph=icon;ForeColor=color;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;TabStop=false;}
        protected override void OnPaint(PaintEventArgs e){float n=Math.Min(Math.Min(Width,Height)-4,ScalePx(this,23));if(n>0)DrawGlyph(e.Graphics,glyph,new RectangleF((Width-n)/2,(Height-n)/2,n,n),ForeColor);}
    }
    sealed class ModernButton : Button
    {
        readonly string glyph;
        readonly bool stacked;
        bool hover;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Primary{get;init;}
        public ModernButton(string icon,bool vertical){glyph=icon;stacked=vertical;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(Parent?.BackColor??Bg);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Width<2||Height<2)return;
            Color fill=Enabled?(hover?(Primary?Color.FromArgb(245,209,124):SelectedColor):BackColor):Color.FromArgb(42,53,65);
            Color ink=Enabled?ForeColor:Muted;
            using var shape=Rounded(new RectangleF(.5f,.5f,Width-1,Height-1),ScalePx(this,stacked?11:12));using var brush=new SolidBrush(fill);g.FillPath(brush,shape);
            int iconSize=ScalePx(this,18),gap=ScalePx(this,5);
            var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter;
            if(stacked){
                int y=Math.Max(2,(Height-iconSize-Font.Height-gap)/2);
                DrawGlyph(g,glyph,new RectangleF((Width-iconSize)/2,y,iconSize,iconSize),ink);
                TextRenderer.DrawText(g,Text,Font,new Rectangle(2,y+iconSize+gap,Math.Max(1,Width-4),Font.Height+2),ink,flags);
            }else if(glyph.Length>0){
                int tw=Text.Length==0?0:TextRenderer.MeasureText(g,Text,Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;
                int total=Math.Min(Width-4,iconSize+(tw>0?gap+tw:0)),x=Math.Max(2,(Width-total)/2);
                DrawGlyph(g,glyph,new RectangleF(x,(Height-iconSize)/2,iconSize,iconSize),ink);
                if(tw>0)TextRenderer.DrawText(g,Text,Font,new Rectangle(x+iconSize+gap,0,Math.Max(1,total-iconSize-gap),Height),ink,flags);
            }else TextRenderer.DrawText(g,Text,Font,ClientRectangle,ink,flags);
            if(Focused&&ShowFocusCues){using var outline=new Pen(ink){DashStyle=DashStyle.Dot};g.DrawPath(outline,shape);}
        }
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
        for(int i=0;i<views.Count;i++){views[i].Visible=i==index;tabs[i].BackColor=i==index?SelectedColor:Bg;tabs[i].ForeColor=i==index?Gold:Muted;tabs[i].Invalidate();}
        views[index].BringToFront();
        if(index==0)RefreshGuildCards();
    }
    void BuildPopup()
    {
        Text="Guildwatch";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;BackColor=Bg;ForeColor=Fore;Font=new Font("Segoe UI",10);AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(408,680);Round(this,16);DpiChanged+=(_,_)=>{using var p=Rounded(new RectangleF(0,0,Width,Height),ScalePx(this,16));var old=Region;Region=new Region(p);old?.Dispose();};
        var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=0,Padding=new Padding(1),BackColor=Bg};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(shell);
        shell.Paint+=(_,e)=>{if(shell.Width<2||shell.Height<2)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using var p=new Pen(Color.FromArgb(61,82,104));using var outline=Rounded(new RectangleF(.5f,.5f,shell.Width-1,shell.Height-1),ScalePx(shell,16));e.Graphics.DrawPath(p,outline);};
        var header=new TableLayoutPanel{ColumnCount=3,RowCount=1,Padding=new Padding(16,7,12,5),Margin=Padding.Empty,BackColor=Bg};
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,49));header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,35));
        var emblem=new PictureBox{Dock=DockStyle.Fill,Margin=new Padding(0,3,5,3),SizeMode=PictureBoxSizeMode.Zoom,Image=DrawShield(96)};
        header.Controls.Add(emblem,0,0);var brand=new TableLayoutPanel{ColumnCount=1,RowCount=0,Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Bg};brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        AddRow(brand,LabelFor("Guildwatch",18,true,Gold),31);AddRow(brand,LabelFor("DESKTOP COMPANION",9,false,Fore),19);header.Controls.Add(brand,1,0);
        var close=Action("",glyph:"close");close.BackColor=Bg;close.Dock=DockStyle.Fill;close.AccessibleName="Popup schließen";close.Click+=(_,_)=>Hide();header.Controls.Add(close,2,0);AddRow(shell,header,72);
        var nav=new TableLayoutPanel{ColumnCount=4,RowCount=1,Margin=new Padding(12,3,12,0)};
        foreach(var entry in new[]{("Übersicht","dashboard"),("Gilden","users"),("Addon","cube"),("System","settings")})
        {
            int index=tabs.Count;nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));var b=Action(entry.Item1,glyph:entry.Item2,stacked:true);b.Font=new Font("Segoe UI",9);b.Dock=DockStyle.Fill;b.Margin=new Padding(2);b.Click+=(_,_)=>SelectTab(index);tabs.Add(b);nav.Controls.Add(b,index,0);
        }
        AddRow(shell,nav,62);
        var rule=Rule();rule.Margin=new Padding(14,9,14,9);AddRow(shell,rule,19);
        int pageRow=shell.RowCount++;shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));pages.Dock=DockStyle.Fill;pages.Margin=Padding.Empty;shell.Controls.Add(pages,0,pageRow);
        var home=Page();
        var statusCard=Card();
        var statusHead=new TableLayoutPanel{ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        statusHead.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,28));statusHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        statusIcon.Dock=DockStyle.Fill;statusIcon.Margin=Padding.Empty;statusHead.Controls.Add(statusIcon,0,0);
        statusTitle.Font=new Font("Segoe UI Semibold",12);statusTitle.TextAlign=ContentAlignment.MiddleLeft;statusTitle.Dock=DockStyle.Fill;statusTitle.Margin=new Padding(4,0,0,0);statusHead.Controls.Add(statusTitle,1,0);
        AddRow(statusCard,statusHead,28);
        AddRow(statusCard,LabelFor("Letzter Sync",10,false,Fore),23);
        overview.Font=new Font("Segoe UI Semibold",21);overview.ForeColor=Gold;overview.TextAlign=ContentAlignment.MiddleLeft;AddRow(statusCard,overview,38);
        AddRow(statusCard,LabelFor("Automatische Prüfung alle 15 Sekunden",9,false,Fore),23);
        AddRow(home,statusCard,146);
        AddRow(home,LabelFor("VERBUNDENE GILDEN",9,true,Muted),28);
        cards.FlowDirection=FlowDirection.TopDown;cards.WrapContents=false;cards.AutoScroll=true;cards.BackColor=Bg;cards.Margin=Padding.Empty;
        cards.Resize+=(_,_)=>ResizeCards();AddRow(home,cards,204);
        sync=Action("Jetzt synchronisieren",true,"refresh");sync.Font=new Font("Segoe UI Semibold",11);sync.Click+=async(_,_)=>await Sync(true);AddRow(home,sync,53);
        var website=new LinkLabel{Text="Guildwatch im Browser öffnen",LinkColor=Gold,ActiveLinkColor=Fore,VisitedLinkColor=Gold,LinkBehavior=LinkBehavior.HoverUnderline,TextAlign=ContentAlignment.MiddleRight,Dock=DockStyle.Fill,Margin=Padding.Empty,Font=new Font("Segoe UI",10)};
        website.LinkClicked+=(_,_)=>Open(Server);
        var webRow=new TableLayoutPanel{ColumnCount=3,RowCount=1,Margin=Padding.Empty};
        webRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));webRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,213));webRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        var webLink=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};webLink.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));webLink.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,20));webLink.Controls.Add(website,0,0);
        var external=new GlyphView("external",Gold){Dock=DockStyle.Fill,Cursor=Cursors.Hand,Margin=new Padding(1,6,3,6)};external.Click+=(_,_)=>Open(Server);webLink.Controls.Add(external,1,0);webRow.Controls.Add(webLink,1,0);AddRow(home,webRow,38);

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
        StyleCheck(guildViews,"Ginvite: News, Gruppen, Loot und Wunschlisten");AddRow(addonPage,guildViews,48);
        StyleCheck(autoAddon,"Addon automatisch aktualisieren");AddRow(addonPage,autoAddon,36);
        addon.ForeColor=Muted;AddRow(addonPage,addon,50);
        install=Action("Addon installieren / aktualisieren");install.Click+=async(_,_)=>await InstallAddon();AddRow(addonPage,install,42);
        var addonSave=Action("Einstellungen speichern",true);addonSave.Click+=(_,_)=>{if(Save())SelectTab(0);else SelectTab(1);};AddRow(addonPage,addonSave,42);

        var system=Page();AddRow(system,LabelFor("System & Updates",16,true),38);
        AddRow(system,LabelFor("Nur signierte Updates · Vertrauensschlüssel: "+(File.Exists(AutoUpdater.TrustFile)?"installiert":"fehlt"),9,false,Muted),35);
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
        ClientSize=new Size(Math.Min(ScalePx(this,408),area.Width),Math.Min(ScalePx(this,680),area.Height));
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
    void ResizeCards()
    {
        int width=cards.ClientSize.Width-1;
        foreach(Control card in cards.Controls)card.Width=Math.Max(100,width);
    }
    static string HistoryFile=>Path.Combine(Root,"sync-history.json");
    void RestoreSyncHistory()
    {
        var history=SyncHistory.Read(HistoryFile);
        foreach(var key in ConfiguredKeys(config)){
            if(!history.TryGetValue(SyncHistory.Id(key),out var saved)||saved is null)continue;
            connections[key]=new Connection{Name=saved.Name??"",Realm=saved.Realm??"",LastSync=saved.LastSync,LastGinvite=saved.LastGinvite,Events=saved.Events,Participants=saved.Participants,Ginvite=saved.Ginvite??"",Status="Noch nicht geprüft"};
        }
    }
    void SaveSyncHistory()
    {
        try{
            var history=new Dictionary<string,SyncHistoryEntry>();
            foreach(var key in ConfiguredKeys(config)){
                if(connections.TryGetValue(key,out var c)&&(c.LastSync.HasValue||c.LastGinvite.HasValue))
                    history[SyncHistory.Id(key)]=new(c.Name,c.Realm,c.LastSync,c.LastGinvite,c.Events,c.Participants,c.Ginvite);
            }
            SyncHistory.Write(HistoryFile,history);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static bool PopupSelfTest()
    {
        try{
            using var form=new MainForm();
            // Exercise the real popup constructor and each tab without showing the form or starting sync.
            if(form.views.Count!=4||form.tabs.Count!=4||form.sync is null||form.install is null)return false;
            for(int i=0;i<4;i++)form.SelectTab(i);
            form.notify.Visible=false;form.notify.Dispose();form.http.Dispose();form.github.Dispose();form.brandIcon?.Dispose();
            return true;
        }catch(Exception e){Console.Error.WriteLine(e);return false;}
    }
    void RefreshOverview(Connection?[]? current=null)
    {
        current??=ConfiguredKeys(config).Select(k=>connections.TryGetValue(k,out var c)?c:null).ToArray();
        var last=current.Select(c=>c?.LastSync).Concat(current.Select(c=>c?.LastGinvite)).Max();
        overview.Text=last.HasValue?(last.Value.Date==DateTime.Today?last.Value.ToString("HH:mm:ss"):last.Value.ToString("dd.MM. HH:mm")):"Noch kein Sync";
        bool healthy=current.Length>0&&current.All(c=>c!=null&&c.Healthy&&!c.GinviteError);
        statusTitle.Text=current.Length==0?"Nicht eingerichtet":working?"Synchronisiere …":healthy?"Synchronisiert":current.All(c=>c==null)?"Noch nicht geprüft":"Sync prüfen";
        statusTitle.ForeColor=healthy&&!working?SuccessColor:Gold;statusIcon.ForeColor=statusTitle.ForeColor;statusIcon.Glyph=working?"refresh":healthy?"check":"alert";
    }
    void RefreshGuildCards()
    {
        var keys=ConfiguredKeys(config).ToArray();
        foreach(var key in connections.Keys.Where(k=>!keys.Contains(k)).ToArray())connections.Remove(key);
        var current=keys.Select(k=>connections.TryGetValue(k,out var c)?c:null).ToArray();
        RefreshOverview(current);
        cards.SuspendLayout();
        while(cards.Controls.Count>0)cards.Controls[0].Dispose();
        if(keys.Length==0){var empty=LabelFor("Noch keine Gilde verbunden. Im Tab Gilden einen Upload-Key hinzufügen.",10,false,Muted);empty.Height=80;cards.Controls.Add(empty);}
        for(int i=0;i<keys.Length;i++){
            var c=current[i];var tile=Card();tile.Height=ScalePx(cards,190);tile.Padding=new Padding(ScalePx(cards,13));tile.Margin=new Padding(0,0,0,ScalePx(cards,8));
            int Px(int n)=>ScalePx(cards,n);
            void Row(TableLayoutPanel layout,Control control,int height)=>AddRow(layout,control,Px(height));
            var top=new TableLayoutPanel{ColumnCount=3,RowCount=1,Margin=Padding.Empty};
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,Px(46)));top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,Px(27)));
            var shield=new GlyphView("shield",Gold){BackColor=SelectedColor,Dock=DockStyle.Fill,Margin=new Padding(0,2,5,2)};Round(shield,9);top.Controls.Add(shield,0,0);
            var identity=new TableLayoutPanel{ColumnCount=1,RowCount=0,Dock=DockStyle.Fill,Margin=Padding.Empty};
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            Row(identity,LabelFor(c?.Name is {Length:>0}?c.Name:"Gildenverbindung "+(i+1),12,true,Fore),25);
            Row(identity,LabelFor(c?.Realm is {Length:>0}?c.Realm:"Realm noch nicht erkannt",9,false,Muted),20);top.Controls.Add(identity,1,0);
            bool ok=c?.Healthy==true&&!c.GinviteError;
            var mark=new GlyphView(ok?"check":"alert",ok?SuccessColor:Gold){Dock=DockStyle.Fill,Margin=Padding.Empty};top.Controls.Add(mark,2,0);
            Row(tile,top,48);Row(tile,Rule(),13);
            var stats=new TableLayoutPanel{ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            TableLayoutPanel Metric(string name,string value){var m=new TableLayoutPanel{ColumnCount=1,RowCount=0,Dock=DockStyle.Fill,Margin=Padding.Empty};m.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Row(m,LabelFor(name,9),23);Row(m,LabelFor(value,14,true),28);return m;}
            stats.Controls.Add(Metric("Termine",c?.LastSync.HasValue==true?c.Events.ToString():"–"),0,0);
            stats.Controls.Add(Metric("Teilnehmereinträge",c?.LastSync.HasValue==true?c.Participants.ToString():"–"),1,0);Row(tile,stats,53);
            string footer=c?.Ginvite is {Length:>0}?c.Ginvite:"Ginvite: noch nicht geprüft";
            Row(tile,LabelFor(footer,9,false,c?.GinviteError==true?Gold:Fore),23);
            string summary=c?.LastSync is DateTime time?$"{c.Status} · {time:HH:mm:ss}":c?.Status??"Noch nicht geprüft";
            var statusLine=LabelFor(summary,9,false,ok?Muted:Gold);Row(tile,statusLine,20);
            if(c is not null&&!ok&&c.Detail.Length>0){tile.Height+=Px(44);var detail=LabelFor(c.Detail,9,false,Gold);detail.AutoEllipsis=false;Row(tile,detail,44);}
            cards.Controls.Add(tile);
        }
        cards.ResumeLayout(true);ResizeCards();RefreshKeyList();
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
