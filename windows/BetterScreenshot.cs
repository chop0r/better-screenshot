using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed class CaptureTray : Form {
    readonly NotifyIcon tray=new NotifyIcon();
    readonly Shortcut shortcut;
    bool replace=SettingsWindow.Read("Screenshot","ReplaceShortcut",1,1)==1;
    SettingsWindow settings;
    bool busy;
    internal CaptureTray() {
        var menu=new ContextMenuStrip();
        menu.Items.Add("Capture",null,(s,e)=>TakeCapture());
        menu.Items.Add("Edit clipboard image",null,(s,e)=>{
            try {using(var bitmap=ClipImage.Read(Clipboard.GetDataObject()))if(bitmap!=null)new Editor(new Bitmap(bitmap)).Show();}
            catch(Exception ex){MessageBox.Show(ex.Message,"Better Screenshot");}
        });
        menu.Items.Add("Settings…",null,(s,e)=>OpenSettings());
        menu.Items.Add("Exit",null,(s,e)=>Application.ExitThread());
        tray.Text="Better Screenshot";tray.Icon=SystemIcons.Information;tray.ContextMenuStrip=menu;tray.Visible=true;
        tray.DoubleClick+=(s,e)=>TakeCapture();
        var handle=Handle;
        shortcut=new Shortcut(this,(key,win)=>{
            if(key!='S')return false;
            bool shift=Native.Down(0x10),ctrl=Native.Down(0x11),alt=Native.Down(0x12);
            return (replace && win && shift && !ctrl && !alt)||(!win && ctrl && alt && !shift);
        },key=>TakeCapture());
        if(!shortcut.Installed)tray.ShowBalloonTip(5000,"Better Screenshot","Hotkeys unavailable. Capture from the tray.",ToolTipIcon.Warning);
    }
    void OpenSettings() {
        if(settings!=null && !settings.IsDisposed){settings.Activate();return;}
        settings=new SettingsWindow("Better Screenshot Settings",186);
        settings.Info("Capture shortcut","Win + Shift + S / Ctrl + Alt + S");
        settings.Choice("Thumbnail position",new[]{"Bottom left","Bottom right","Top left","Top right"},
            SettingsWindow.Read("Screenshot","Corner",1,3),v=>SettingsWindow.Write("Screenshot","Corner",v));
        settings.Choice("Show thumbnail for",new[]{"3 seconds","6 seconds","10 seconds"},
            SettingsWindow.Read("Screenshot","Duration",1,2),v=>SettingsWindow.Write("Screenshot","Duration",v));
        settings.Choice("Appearance",new[]{"Light","Dark"},
            SettingsWindow.Read("Screenshot","Dark",0,1),v=>SettingsWindow.Write("Screenshot","Dark",v));
        settings.Toggle("Replace Windows shortcut",replace,v=>{
            replace=v;SettingsWindow.Write("Screenshot","ReplaceShortcut",v?1:0);
        });
        settings.Show();
    }
    void TakeCapture() {
        if(busy)return;
        busy=true;
        try {
            var screen=SystemInformation.VirtualScreen;
            using(var desktop=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppArgb)) {
                using(var g=Graphics.FromImage(desktop))g.CopyFromScreen(screen.Location,Point.Empty,screen.Size,CopyPixelOperation.SourceCopy);
                using(var picker=new Picker(desktop,screen)) {
                    if(picker.ShowDialog()!=DialogResult.OK || picker.Selection.Width<2 || picker.Selection.Height<2)return;
                    using(var image=desktop.Clone(picker.Selection,PixelFormat.Format32bppArgb)) {
                        ClipImage.Write(image);
                        new Preview(new Bitmap(image)).Show();
                    }
                }
            }
        } catch(Exception e){MessageBox.Show(e.Message,"Better Screenshot");}
        finally {busy=false;}
    }
    protected override void Dispose(bool disposing) {
        if(disposing){if(shortcut!=null)shortcut.Dispose();tray.Dispose();}
        base.Dispose(disposing);
    }
}

internal sealed class Picker : Form {
    [StructLayout(LayoutKind.Sequential)] struct RECT {internal int left,top,right,bottom;}
    delegate bool EnumProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out RECT rect,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int GetCloaked(IntPtr hwnd,int attr,out int value,int size);
    readonly Bitmap desktop;
    readonly Rectangle screen;
    readonly List<Rectangle> windows=new List<Rectangle>();
    Point start;
    bool drag;
    int mode;
    readonly bool dark=SettingsWindow.Read("Screenshot","Dark",0,1)==1;
    internal Rectangle Selection{get;private set;}
    internal Picker(Bitmap desktop,Rectangle screen) {
        this.desktop=desktop;this.screen=screen;
        EnumWindows((hwnd,data)=>{
            if(!IsWindowVisible(hwnd)||GetWindowTextLength(hwnd)==0)return true;
            int cloaked; if(GetCloaked(hwnd,14,out cloaked,4)==0 && cloaked!=0)return true;
            RECT r;
            if(DwmGetWindowAttribute(hwnd,9,out r,16)!=0 && !GetWindowRect(hwnd,out r))return true;
            var bounds=Rectangle.Intersect(screen,Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom));
            if(bounds.Width>20 && bounds.Height>20)windows.Add(bounds);
            return true;
        },IntPtr.Zero);
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;TopMost=true;Bounds=screen;KeyPreview=true;DoubleBuffered=true;Cursor=Cursors.Cross;
    }
    Rectangle Local(Rectangle rect) {rect.Offset(-screen.X,-screen.Y);return Rectangle.Intersect(ClientRectangle,rect);}
    static Rectangle Between(Point a,Point b){return Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));}
    void UpdateSelection(Point p){
        if(mode==0){if(drag)Selection=Rectangle.Intersect(ClientRectangle,Between(start,p));}
        else {
            var global=new Point(p.X+screen.X,p.Y+screen.Y);
            if(mode==1)Selection=Local(windows.FirstOrDefault(x=>x.Contains(global)));
            else Selection=Local(Screen.FromPoint(global).Bounds);
        }
        Invalidate();
    }
    static readonly string[] ModeLabels={"Area","Window","Screen"};
    static readonly int[] ModeWidths={40,60,55};

    Rectangle ToolbarBounds(Point pointer) {
        var monitor=Local(Screen.FromPoint(new Point(pointer.X+screen.X,pointer.Y+screen.Y)).Bounds);
        if(monitor.IsEmpty)monitor=ClientRectangle;
        return new Rectangle(monitor.X+(monitor.Width-268)/2,monitor.Y+68,268,34);
    }

    static void FillRounded(Graphics graphics, Rectangle bounds, int radius, Color color) {
        int diameter=radius*2;
        using(var path=new System.Drawing.Drawing2D.GraphicsPath())
        using(var brush=new SolidBrush(color)) {
            path.AddArc(bounds.Left,bounds.Top,diameter,diameter,180,90);
            path.AddArc(bounds.Right-diameter,bounds.Top,diameter,diameter,270,90);
            path.AddArc(bounds.Right-diameter,bounds.Bottom-diameter,diameter,diameter,0,90);
            path.AddArc(bounds.Left,bounds.Bottom-diameter,diameter,diameter,90,90);
            path.CloseFigure();
            graphics.FillPath(brush,path);
        }
    }

    Rectangle ModeBounds(Rectangle toolbar, int index) {
        int left=toolbar.X+16;
        for(int i=0;i<index;i++)left+=ModeWidths[i];
        return new Rectangle(left,toolbar.Y+7,ModeWidths[index],20);
    }

    void ChangeMode(int value, Point pointer) {
        mode=value;
        Selection=Rectangle.Empty;
        UpdateSelection(pointer);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var graphics=e.Graphics;
        graphics.DrawImageUnscaled(desktop,0,0);
        using(var dim=new SolidBrush(Color.FromArgb(115,0,0,0)))graphics.FillRectangle(dim,ClientRectangle);
        graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(Selection.Width>1 && Selection.Height>1){
            graphics.DrawImage(desktop,Selection,Selection,GraphicsUnit.Pixel);
            using(var pen=new Pen(Color.FromArgb(0,122,255),2))
                graphics.DrawRectangle(pen,Selection.X+1,Selection.Y+1,Selection.Width-2,Selection.Height-2);
            if(mode==0){
                string size=String.Format("{0} × {1}",Selection.Width,Selection.Height);
                var badge=new Rectangle(Selection.X,Math.Max(0,Selection.Y-24),size.Length*7+12,18);
                FillRounded(graphics,badge,5,Color.FromArgb(179,0,0,0));
                using(var digits=new Font("Consolas",11,FontStyle.Regular,GraphicsUnit.Pixel))
                    TextRenderer.DrawText(graphics,size,digits,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
        if(drag)return;
        var toolbar=ToolbarBounds(PointToClient(Cursor.Position));
        FillRounded(graphics,toolbar,12,dark?Color.FromArgb(239,33,36,37):Color.FromArgb(210,172,198,211));
        FillRounded(graphics,new Rectangle(toolbar.X+16,toolbar.Y+7,155,20),5,dark?Color.FromArgb(58,62,65):Color.FromArgb(34,70,119,145));
        using(var modeFont=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var hintFont=new Font("Segoe UI",11,FontStyle.Regular,GraphicsUnit.Pixel)){
            var alignment=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
            for(int i=0;i<ModeLabels.Length;i++){
                var button=ModeBounds(toolbar,i);
                if(i==mode)FillRounded(graphics,button,5,dark?Color.FromArgb(110,115,121):Color.FromArgb(39,81,101));
                TextRenderer.DrawText(graphics,ModeLabels[i],modeFont,button,i==mode||dark?Color.White:Color.FromArgb(15,35,47),alignment);
            }
            var hint=new Rectangle(toolbar.X+177,toolbar.Y,82,toolbar.Height);
            TextRenderer.DrawText(graphics,"Esc — cancel",hintFont,hint,dark?Color.Silver:Color.FromArgb(26,45,56),alignment);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        var toolbar=ToolbarBounds(e.Location);
        if(toolbar.Contains(e.Location)){
            for(int i=0;i<ModeLabels.Length;i++){
                if(ModeBounds(toolbar,i).Contains(e.Location)){
                    ChangeMode(i,e.Location);
                    break;
                }
            }
            return;
        }
        if(mode!=0){UpdateSelection(e.Location);if(Selection.Width>1){DialogResult=DialogResult.OK;Close();}return;}
        start=e.Location;drag=true;Capture=true;UpdateSelection(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        Cursor=!drag && ToolbarBounds(e.Location).Contains(e.Location)?Cursors.Default:Cursors.Cross;
        UpdateSelection(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||!drag)return;
        UpdateSelection(e.Location);drag=false;Capture=false;
        if(Selection.Width>1&&Selection.Height>1){DialogResult=DialogResult.OK;Close();}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){DialogResult=DialogResult.Cancel;Close();return true;}
        if(key==Keys.A||key==Keys.W||key==Keys.S){
            if(!drag)ChangeMode(key==Keys.A?0:key==Keys.W?1:2,PointToClient(Cursor.Position));
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
}

internal sealed class Preview : Form {
    readonly Bitmap image;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    bool hover;
    internal Preview(Bitmap image){
        this.image=image;
        Text="Better Screenshot";FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;DoubleBuffered=true;Cursor=Cursors.Hand;
        Width=240;Height=150;BackColor=Color.FromArgb(33,33,33);
        using(var path=Editor.Round(ClientRectangle,8))Region=new Region(path);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        int corner=SettingsWindow.Read("Screenshot","Corner",1,3);
        Location=new Point(corner%2==0?area.Left+12:area.Right-Width-12,corner<2?area.Bottom-Height-12:area.Top+12);
        timer.Interval=new[]{3000,6000,10000}[SettingsWindow.Read("Screenshot","Duration",1,2)];
        timer.Tick+=(s,e)=>Close();
        Shown+=(s,e)=>{if(!hover)timer.Start();};
        MouseEnter+=(s,e)=>{hover=true;timer.Stop();Invalidate();};
        MouseLeave+=(s,e)=>{hover=false;timer.Start();Invalidate();};
        MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left){new Editor(new Bitmap(image)).Show();Close();}};
    }
    protected override void OnPaint(PaintEventArgs e) {
        float scale=Math.Max((float)Width/image.Width,(float)Height/image.Height);
        float width=image.Width*scale,height=image.Height*scale;
        e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(image,(Width-width)/2,(Height-height)/2,width,height);
        var footer=new Rectangle(0,Height-21,Width,21);
        using(var fill=new SolidBrush(Color.FromArgb(150,0,0,0)))e.Graphics.FillRectangle(fill,footer);
        TextRenderer.DrawText(e.Graphics,hover?"Click to edit":"✓ Copied",Font,footer,Color.White,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override void Dispose(bool disposing){if(disposing){timer.Dispose();image.Dispose();}base.Dispose(disposing);}
}

internal sealed class Annotation {
    internal string Tool,Text;
    internal Color Ink=Color.OrangeRed;
    internal float Stroke=5;
    internal int Number;
    internal Annotation Original;
    internal Rectangle Region(Bitmap image){
        var a=Points[0];var b=Points[Points.Count-1];
        return Rectangle.Intersect(new Rectangle(Point.Empty,image.Size),
            Rectangle.FromLTRB((int)Math.Floor(Math.Min(a.X,b.X)),(int)Math.Floor(Math.Min(a.Y,b.Y)),
                (int)Math.Ceiling(Math.Max(a.X,b.X)),(int)Math.Ceiling(Math.Max(a.Y,b.Y))));
    }
    internal readonly List<PointF> Points=new List<PointF>();
    internal void Draw(Graphics g,Bitmap source){
        if(Points.Count==0)return;
        var a=Points[0];var b=Points[Points.Count-1];
        if(Tool=="Crop")return;
        if(Tool=="Mosaic"){
            var box=Region(source);
            if(box.Width<2||box.Height<2)return;
            const int tile=16;
            using(var fill=new SolidBrush(Color.Black)){
                for(int y=box.Top;y<box.Bottom;y+=tile){
                    for(int x=box.Left;x<box.Right;x+=tile){
                        int w=Math.Min(tile,box.Right-x),h=Math.Min(tile,box.Bottom-y);
                        fill.Color=Color.FromArgb(255,source.GetPixel(x+w/2,y+h/2));
                        g.FillRectangle(fill,x,y,w,h);
                    }
                }
            }
            return;
        }
        using(var pen=new Pen(Ink,Stroke){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            if((Tool=="Pen" || Tool=="Highlighter") && Points.Count>1){
                if(Tool=="Highlighter"){pen.Color=Color.FromArgb(115,Ink);pen.Width=Stroke*3;}
                g.DrawLines(pen,Points.ToArray());
            }
            if(Tool=="Line" && a!=b)g.DrawLine(pen,a,b);
            if(Tool=="Oval")g.DrawEllipse(pen,Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
            if(Tool=="Step"){
                using(var brush=new SolidBrush(Ink))g.FillEllipse(brush,a.X-13,a.Y-13,26,26);
                using(var font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                    g.DrawString(Number.ToString(),font,Brushes.White,new RectangleF(a.X-13,a.Y-13,26,26),format);
            }
            if(Tool=="Rectangle")g.DrawRectangle(pen,Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
            if(Tool=="Arrow" && a!=b){using(var cap=new AdjustableArrowCap(4,5)){pen.CustomEndCap=cap;g.DrawLine(pen,a,b);}}
            if(Tool=="Text" && Text!=null)using(var font=new Font("Segoe UI",24,FontStyle.Bold,GraphicsUnit.Pixel))using(var brush=new SolidBrush(Ink))g.DrawString(Text,font,brush,a);
        }
    }
}

internal sealed class Editor : Form {
    readonly Bitmap image;
    readonly bool dark=SettingsWindow.Read("Screenshot","Dark",0,1)==1;
    Color ToolbarSurface{get{return dark?Color.FromArgb(44,48,50):Color.FromArgb(237,238,240);}}
    Color ToolbarInk{get{return dark?Color.Gainsboro:Color.FromArgb(61,62,65);}}
    Color ButtonSurface{get{return dark?Color.FromArgb(72,75,78):Color.FromArgb(227,228,231);}}
    readonly List<Annotation> annotations=new List<Annotation>();
    readonly Stack<Annotation> redo=new Stack<Annotation>();
    readonly ToolTip tips=new ToolTip();
    readonly Panel canvas=new CanvasPanel();
    string tool="Pointer";
    bool straighten=true;
    Color ink=Color.OrangeRed;
    float stroke=5;
    readonly List<Button> toolButtons=new List<Button>();
    Annotation active;
    internal Editor(Bitmap image){
        this.image=image;Text="Screenshot Editor";Width=986;Height=900;KeyPreview=true;
        FormBorderStyle=FormBorderStyle.Sizable;
        BackColor=Color.FromArgb(33,33,33);
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",9);MinimumSize=new Size(650,390);
        var header=new Panel{Dock=DockStyle.Top,Height=70,BackColor=ToolbarSurface};
        var tools=new FlowLayoutPanel{Dock=DockStyle.Fill,Height=31,Padding=new Padding(10,3,0,0),WrapContents=false};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Right,Width=208,Height=34,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,3,6,0),WrapContents=false};
        actions.Controls.Add(ToolButton("Copy",Copy,true));
        actions.Controls.Add(ToolButton("Save…",Save,false));
        actions.Controls.Add(IconButton("↪","Redo",Redo));
        actions.Controls.Add(IconButton("↶","Undo",Undo));
        foreach(var entry in new[]{"↖|Pointer","✎|Pen","▱|Highlighter","╱|Line","↗|Arrow","□|Rectangle","○|Oval","Aa|Text","①|Step","▦|Mosaic","⌗|Crop"}){
            var parts=entry.Split('|');
            string current=parts[1];
            var button=IconButton(parts[0],current,()=>{tool=current;UpdateToolButtons();});
            button.Tag=current;
            toolButtons.Add(button);tools.Controls.Add(button);
        }
        UpdateToolButtons();
        var palette=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=34,Padding=new Padding(15,5,0,0),WrapContents=false};
        foreach(var color in new[]{Color.FromArgb(255,59,48),Color.DarkOrange,Color.Gold,Color.LimeGreen,
                                  Color.FromArgb(0,122,255),Color.Black,Color.White}){
            Color current=color;
            palette.Controls.Add(ColorButton(color,color.Name,()=>{ink=current;palette.Invalidate(true);},16,14));
        }
        Button custom=null;
        custom=ToolButton(" ",()=>{
            using(var dialog=new ColorDialog{Color=ink,FullOpen=true})
                if(dialog.ShowDialog(this)==DialogResult.OK){ink=dialog.Color;custom.Invalidate();}
        },false);
        custom.Width=31;custom.Margin=new Padding(0,0,13,0);custom.AccessibleName="Custom color";
        custom.Paint+=(sender,e)=>{
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var shapePath=Round(new Rectangle(2,2,26,17),5))
                using(var brush=new SolidBrush(ink))e.Graphics.FillPath(brush,shapePath);
        };
        palette.Controls.Add(custom);
        foreach(var width in new[]{2,5,9}){
            int selectedWidth=width;
            var weight=ToolButton(width==2?"Thin":width==5?"Medium":"Thick",()=>{
                stroke=selectedWidth;
                foreach(var c in palette.Controls.OfType<Button>()) if(c.Tag is int)c.Invalidate();
            },false);
            weight.Margin=new Padding(0);weight.Tag=selectedWidth;
            weight.Paint+=(sender,e)=>PaintPill(weight,e.Graphics,stroke==selectedWidth?(dark?Color.DimGray:Color.White):ButtonSurface);
            palette.Controls.Add(weight);
        }
        var shape=new CheckBox{Text="Straighten shapes",AutoSize=true,Checked=true,Margin=new Padding(14,3,7,0),
            ForeColor=ToolbarInk};
        shape.CheckedChanged+=(sender,e)=>straighten=shape.Checked;
        palette.Controls.Add(shape);
        palette.Controls.Add(new Label{Text="Shift — straight angles / square",AutoSize=true,ForeColor=dark?Color.Silver:Color.DimGray,Margin=new Padding(4,5,0,0)});
        var topRow=new Panel{Dock=DockStyle.Fill};topRow.Controls.Add(tools);topRow.Controls.Add(actions);
        header.Controls.Add(topRow);header.Controls.Add(palette);
        canvas.Dock=DockStyle.Fill;canvas.BackColor=Color.FromArgb(32,32,32);
        canvas.Paint+=(s,e)=>{
            var rect=ImageRect();
            var viewport=Viewport(image,annotations);
            if(rect.Width<=0 || rect.Height<=0)return;
            e.Graphics.DrawImage(image,rect,viewport,GraphicsUnit.Pixel);
            var state=e.Graphics.Save();
            e.Graphics.SetClip(rect);
            e.Graphics.TranslateTransform(rect.X,rect.Y);
            e.Graphics.ScaleTransform(rect.Width/viewport.Width,rect.Height/viewport.Height);
            e.Graphics.TranslateTransform(-viewport.X,-viewport.Y);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var op in annotations)op.Draw(e.Graphics,image);
            if(active!=null){
                if(active.Tool=="Crop"){
                    using(var outline=new Pen(Color.DeepSkyBlue,2){DashStyle=DashStyle.Dash})
                        e.Graphics.DrawRectangle(outline,active.Region(image));
                }else active.Draw(e.Graphics,image);
            }
            e.Graphics.Restore(state);
        };
        canvas.Resize+=(s,e)=>canvas.Invalidate();
        canvas.MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left || tool=="Pointer" || !ImageRect().Contains(e.Location))return;
            if(tool=="Step"){
                var op=new Annotation{Tool=tool,Ink=ink,Number=annotations.Count(x=>x.Tool=="Step")+1};
                op.Points.Add(ImagePoint(e.Location));AddAnnotation(op);return;
            }
            if(tool=="Text"){
                var value=AskText();
                if(!String.IsNullOrWhiteSpace(value)) {
                    var item=new Annotation{Tool=tool,Text=value,Ink=ink,Stroke=stroke};item.Points.Add(ImagePoint(e.Location));
                    AddAnnotation(item);
                }
                return;
            }
            active=new Annotation{Tool=tool,Ink=ink,Stroke=stroke};active.Points.Add(ImagePoint(e.Location));canvas.Capture=true;
        };
        canvas.MouseMove+=(s,e)=>{
            if(active==null)return;
            var p=Constrain(active,ImagePoint(e.Location));
            if(active.Tool!="Pen" && active.Tool!="Highlighter" && active.Points.Count>1)active.Points[1]=p;else active.Points.Add(p);
            canvas.Invalidate();
        };
        canvas.MouseUp+=(s,e)=>{
            if(active==null)return;
            active.Points.Add(Constrain(active,ImagePoint(e.Location)));
            if((active.Tool!="Crop" && active.Tool!="Mosaic") || (active.Region(image).Width>1 && active.Region(image).Height>1)){
                var snapped=straighten&&active.Tool=="Pen"?Straighten(active):null;
                AddAnnotation(snapped??active);
            }
            active=null;canvas.Capture=false;canvas.Invalidate();
        };
        Controls.Add(canvas);Controls.Add(header);
    }
    internal static GraphicsPath Round(Rectangle r,int radius) {
        var path=new GraphicsPath();
        int d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        if(d<=1){path.AddRectangle(r);return path;}
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    Button ColorButton(Color color,string label,Action action,int size,int gap){
        var b=new Button{Width=size,Height=size,BackColor=ToolbarSurface,FlatStyle=FlatStyle.Flat,
            Margin=new Padding(0,0,gap,0),AccessibleName=label};
        b.FlatAppearance.BorderSize=0;
        b.Paint+=(sender,e)=>{e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var fill=new SolidBrush(color))e.Graphics.FillEllipse(fill,1,1,size-2,size-2);if(color==Color.White)e.Graphics.DrawEllipse(Pens.LightGray,1,1,size-2,size-2);};
        b.Click+=(sender,e)=>action();tips.SetToolTip(b,label);return b;
    }
    Button IconButton(string glyph,string label,Action action){
        var button=ToolButton(glyph,action,false);button.Width=25;
        button.AccessibleName=label;tips.SetToolTip(button,label);
        button.Paint+=(sender,e)=>PaintIcon(button,e.Graphics,label,glyph);
        return button;
    }
    void PaintIcon(Button button,Graphics g,string label,string glyph){
        var bounds=button.ClientRectangle;
        g.Clear(ToolbarSurface);g.SmoothingMode=SmoothingMode.AntiAlias;
        bool selected=(string)button.Tag==tool;
        bool hover=bounds.Contains(button.PointToClient(Cursor.Position));
        using(var path=Round(Rectangle.Inflate(bounds,-1,-1),6))
            using(var brush=new SolidBrush(dark?(selected||hover?ButtonSurface:ToolbarSurface):(selected?Color.FromArgb(215,218,222):hover?Color.FromArgb(224,226,229):Color.FromArgb(233,234,236))))
                g.FillPath(brush,path);
        var state=g.Save();
        g.TranslateTransform((bounds.Width-16)/2f,(bounds.Height-16)/2f);
        using(var pen=new Pen(ToolbarInk,1.25f)){
            switch(label){
                case "Pointer":g.DrawLines(pen,new[]{new Point(4,2),new Point(4,13),new Point(7,10),new Point(10,14),new Point(12,13),new Point(9,9),new Point(13,9),new Point(4,2)});break;
                case "Pen":g.DrawLines(pen,new[]{new Point(3,13),new Point(4,9),new Point(11,2),new Point(14,5),new Point(7,12),new Point(3,13)});break;
                case "Highlighter":g.DrawLines(pen,new[]{new Point(2,13),new Point(5,9),new Point(11,3),new Point(14,6),new Point(8,12),new Point(2,13)});break;
                case "Line":g.DrawLine(pen,3,13,13,3);break;
                case "Arrow":g.DrawLine(pen,3,13,13,3);g.DrawLines(pen,new[]{new Point(7,3),new Point(13,3),new Point(13,9)});break;
                case "Rectangle":g.DrawRectangle(pen,2,3,12,10);break;
                case "Oval":g.DrawEllipse(pen,2,2,12,12);break;
                case "Mosaic":
                    g.DrawRectangle(pen,2,2,12,12);for(int i=6;i<14;i+=4){g.DrawLine(pen,i,2,i,14);g.DrawLine(pen,2,i,14,i);}break;
                case "Crop":
                    g.DrawLines(pen,new[]{new Point(5,1),new Point(5,11),new Point(15,11)});
                    g.DrawLines(pen,new[]{new Point(1,5),new Point(11,5),new Point(11,15)});break;
                case "Undo":
                case "Redo":
                    if(label=="Redo"){g.TranslateTransform(16,0);g.ScaleTransform(-1,1);}
                    g.DrawArc(pen,4,4,9,8,220,220);g.DrawLines(pen,new[]{new Point(6,2),new Point(3,5),new Point(7,6)});break;
                default:TextRenderer.DrawText(g,glyph,Font,new Rectangle(0,0,16,16),ToolbarInk,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);break;
            }
        }
        g.Restore(state);
    }
    void PaintPill(Button button,Graphics g,Color surface){
        g.Clear(ToolbarSurface);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(Rectangle.Inflate(button.ClientRectangle,-1,-1),7))
            using(var fill=new SolidBrush(surface))g.FillPath(fill,path);
        TextRenderer.DrawText(g,button.Text,Font,button.ClientRectangle,button.ForeColor,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }
    void AddAnnotation(Annotation annotation){annotations.Add(annotation);redo.Clear();canvas.Invalidate();}
    Button ToolButton(string label,Action action,bool primary){
        var b=new Button{Text=label,Height=23,Width=Math.Max(48,TextRenderer.MeasureText(label,Font).Width+14),AutoSize=false,FlatStyle=FlatStyle.Flat,Margin=new Padding(3,1,0,0),
            BackColor=primary?Color.FromArgb(0,113,237):ButtonSurface,
            ForeColor=primary?Color.White:ToolbarInk};
        b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>action();
        b.Paint+=(sender,e)=>PaintPill(b,e.Graphics,primary?Color.FromArgb(0,113,237):(dark?ButtonSurface:Color.White));
        return b;
    }
    void UpdateToolButtons(){
        foreach(var button in toolButtons)button.Invalidate();
    }
    sealed class CanvasPanel:Panel{internal CanvasPanel(){DoubleBuffered=true;}}
    RectangleF ImageRect(){
        var view=Viewport(image,annotations);
        float scale=Math.Max(0,Math.Min((canvas.ClientSize.Width-46f)/view.Width,(canvas.ClientSize.Height-52f)/view.Height));
        float w=view.Width*scale,h=view.Height*scale;
        return new RectangleF((canvas.ClientSize.Width-w)/2,(canvas.ClientSize.Height-h)/2,w,h);
    }
    PointF ImagePoint(Point p){
        var r=ImageRect();
        var view=Viewport(image,annotations);
        return new PointF(view.X+Math.Max(0,Math.Min(view.Width,(p.X-r.X)*view.Width/r.Width)),
                          view.Y+Math.Max(0,Math.Min(view.Height,(p.Y-r.Y)*view.Height/r.Height)));
    }
    PointF Constrain(Annotation op,PointF p){
        if((ModifierKeys&Keys.Shift)==0)return p;
        var a=op.Points[0];float dx=p.X-a.X,dy=p.Y-a.Y;
        var view=Viewport(image,annotations);
        if(op.Tool=="Rectangle"||op.Tool=="Oval"||op.Tool=="Crop"){
            float side=Math.Max(Math.Abs(dx),Math.Abs(dy));
            int sx=dx<0?-1:1,sy=dy<0?-1:1;
            side=Math.Min(side,Math.Min(sx<0?a.X-view.Left:view.Right-a.X,sy<0?a.Y-view.Top:view.Bottom-a.Y));
            return new PointF(a.X+sx*side,a.Y+sy*side);
        }
        if(op.Tool=="Line"||op.Tool=="Arrow"){
            double angle=Math.Round(Math.Atan2(dy,dx)/(Math.PI/4))*Math.PI/4;
            double length=Math.Sqrt(dx*dx+dy*dy);
            return new PointF((float)(a.X+Math.Cos(angle)*length),(float)(a.Y+Math.Sin(angle)*length));
        }
        return p;
    }
    static double Distance(PointF a,PointF b){
        double x=a.X-b.X,y=a.Y-b.Y;return Math.Sqrt(x*x+y*y);
    }
    static double Variation(double[] values){
        double mean=values.Average();
        return mean<=0?1:Math.Sqrt(values.Average(x=>(x-mean)*(x-mean)))/mean;
    }
    static Annotation Straighten(Annotation raw){
        var pts=raw.Points;if(pts.Count<4)return null;
        var first=pts[0];var last=pts[pts.Count-1];
        double length=0;for(int i=1;i<pts.Count;i++)length+=Distance(pts[i-1],pts[i]);
        if(length<24)return null;
        double chord=Distance(first,last);
        string tool=null;
        if(chord>0.65*length){
            double deviation=pts.Max(p=>Math.Abs((p.X-first.X)*(last.Y-first.Y)-(p.Y-first.Y)*(last.X-first.X))/chord);
            if(deviation<0.08*chord)tool="Line";
        }else if(chord<0.22*length){
            float left=pts.Min(p=>p.X),top=pts.Min(p=>p.Y),right=pts.Max(p=>p.X),bottom=pts.Max(p=>p.Y);
            double rx=(right-left)/2.0,ry=(bottom-top)/2.0;
            if(Math.Min(rx,ry)>8){
                double cx=left+rx,cy=top+ry;
                var shape=pts.Select(p=>new{X=Math.Abs((p.X-cx)/rx),Y=Math.Abs((p.Y-cy)/ry)}).ToArray();
                double box=Variation(shape.Select(p=>Math.Max(p.X,p.Y)).ToArray());
                double oval=Variation(shape.Select(p=>Math.Sqrt(p.X*p.X+p.Y*p.Y)).ToArray());
                if(box<0.10 && box<oval*0.78)tool="Rectangle";else if(oval<0.12)tool="Oval";
                first=new PointF(left,top);last=new PointF(right,bottom);
            }
        }
        if(tool==null)return null;
        var op=new Annotation{Tool=tool,Ink=raw.Ink,Stroke=raw.Stroke,Original=raw};
        op.Points.Add(first);op.Points.Add(last);return op;
    }
    static Rectangle Viewport(Bitmap source,IEnumerable<Annotation> ops){
        var result=new Rectangle(Point.Empty,source.Size);
        foreach(var op in ops)if(op.Tool=="Crop"){
            var clipped=Rectangle.Intersect(result,op.Region(source));
            if(clipped.Width>1&&clipped.Height>1)result=clipped;
        }
        return result;
    }
    string AskText(){
        using(var form=new Form{Text="Annotation",Width=390,Height=145,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false}){
            var input=new TextBox{Dock=DockStyle.Top};
            var ok=new Button{Text="Add",Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};
            form.Controls.Add(input);form.Controls.Add(ok);form.AcceptButton=ok;
            return form.ShowDialog(this)==DialogResult.OK?input.Text:null;
        }
    }
    internal static Bitmap Render(Bitmap source,IEnumerable<Annotation> ops){
        var result=new Bitmap(source);
        var list=ops.ToList();
        using(var g=Graphics.FromImage(result)){g.SmoothingMode=SmoothingMode.AntiAlias;foreach(var op in list)op.Draw(g,source);}
        var view=Viewport(source,list);
        if(view.Size==source.Size)return result;
        using(result)return result.Clone(view,PixelFormat.Format32bppArgb);
    }
    void Undo(){
        if(annotations.Count==0)return;
        int last=annotations.Count-1;var op=annotations[last];redo.Push(op);
        if(op.Original!=null)annotations[last]=op.Original;else annotations.RemoveAt(last);
        canvas.Invalidate();
    }
    void Redo(){
        if(redo.Count==0)return;
        var op=redo.Pop();int last=annotations.Count-1;
        if(last>=0 && op.Original==annotations[last])annotations[last]=op;else annotations.Add(op);
        canvas.Invalidate();
    }
    void Copy(){try{using(var bitmap=Render(image,annotations))ClipImage.Write(bitmap);Close();}catch(Exception e){MessageBox.Show(this,e.Message,Text);}}
    void Save(){
        using(var dialog=new SaveFileDialog{Filter="PNG image|*.png",DefaultExt="png",FileName="Screenshot.png"})
            if(dialog.ShowDialog(this)==DialogResult.OK)try{using(var bitmap=Render(image,annotations))bitmap.Save(dialog.FileName,ImageFormat.Png);}catch(Exception e){MessageBox.Show(this,e.Message,Text);}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==(Keys.Control|Keys.Z)){Undo();return true;}
        if(key==(Keys.Control|Keys.Y)||key==(Keys.Control|Keys.Shift|Keys.Z)){Redo();return true;}
        if(key==(Keys.Control|Keys.C)){Copy();return true;}
        if(key==(Keys.Control|Keys.S)){Save();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void Dispose(bool disposing){if(disposing){tips.Dispose();image.Dispose();}base.Dispose(disposing);}
}

internal static class Program {
    [STAThread] static void Main(string[] args){
        Native.EnableDpi();Application.EnableVisualStyles();
        if(args.Length==1 && args[0]=="--self-test"){
            using(var source=new Bitmap(24,24)){
                var op=new Annotation{Tool="Pen"};op.Points.Add(new PointF(3,3));op.Points.Add(new PointF(20,20));
                using(var edited=Editor.Render(source,new[]{op}))
                using(var decoded=ClipImage.Decode(ClipImage.Encode(edited)))if(decoded.GetPixel(10,10).A==0)Environment.Exit(1);
            }
            return;
        }
        if(args.Length>0){
            bool temp=args.Length==2&&args[0]=="--edit-temp";
            var file=temp?args[1]:args[0];
            try {
                var png=File.ReadAllBytes(file);
                using(var image=ClipImage.Decode(png)){
                    if(temp) {
                        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Better Clipboard","edit");
                        var full=Path.GetFullPath(file);
                        Guid guid;
                        if(String.Equals(Path.GetDirectoryName(full),root,StringComparison.OrdinalIgnoreCase) && Path.GetExtension(full)==".png" && Guid.TryParseExact(Path.GetFileNameWithoutExtension(full),"N",out guid))File.Delete(full);
                    }
                    using(var editor=new Editor(new Bitmap(image)))Application.Run(editor);
                }
            }catch(Exception e){MessageBox.Show(e.Message,"Better Screenshot");Environment.ExitCode=1;}
            return;
        }
        bool first;
        using(var mutex=new Mutex(true,@"Local\BetterScreenshot.Windows",out first)) {
            if(first)using(var tray=new CaptureTray())Application.Run();
        }
    }
}
