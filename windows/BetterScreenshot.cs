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
    bool replace=true;
    bool busy;
    internal CaptureTray() {
        var menu=new ContextMenuStrip();
        menu.Items.Add("Capture",null,(s,e)=>TakeCapture());
        menu.Items.Add("Edit clipboard image",null,(s,e)=>{
            try {using(var bitmap=ClipImage.Read(Clipboard.GetDataObject()))if(bitmap!=null)new Editor(new Bitmap(bitmap)).Show();}
            catch(Exception ex){MessageBox.Show(ex.Message,"Better Screenshot");}
        });
        var sys=new ToolStripMenuItem("Replace Windows Win+Shift+S"){CheckOnClick=true,Checked=true};
        sys.CheckedChanged+=(s,e)=>replace=sys.Checked;menu.Items.Add(sys);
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
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.DrawImageUnscaled(desktop,0,0);
        using(var dim=new SolidBrush(Color.FromArgb(120,0,0,0)))e.Graphics.FillRectangle(dim,ClientRectangle);
        if(Selection.Width>0 && Selection.Height>0){
            e.Graphics.DrawImage(desktop,Selection,Selection,GraphicsUnit.Pixel);
            using(var pen=new Pen(Color.DeepSkyBlue,2))e.Graphics.DrawRectangle(pen,Selection);
        }
        var where=Local(Screen.FromPoint(Cursor.Position).Bounds);
        var label=new Rectangle(where.X+14,where.Y+14,400,34);
        e.Graphics.FillRectangle(Brushes.Black,label);
        TextRenderer.DrawText(e.Graphics, "A: Area   W: Window   S: Screen   Esc: Cancel",Font,label,Color.White,TextFormatFlags.VerticalCenter);
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        if(mode!=0){UpdateSelection(e.Location);if(Selection.Width>1){DialogResult=DialogResult.OK;Close();}return;}
        start=e.Location;drag=true;Capture=true;UpdateSelection(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e){UpdateSelection(e.Location);}
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||!drag)return;
        UpdateSelection(e.Location);drag=false;Capture=false;
        if(Selection.Width>1&&Selection.Height>1){DialogResult=DialogResult.OK;Close();}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){DialogResult=DialogResult.Cancel;Close();return true;}
        if(key==Keys.A||key==Keys.W||key==Keys.S){
            mode=key==Keys.A?0:key==Keys.W?1:2;Selection=Rectangle.Empty;UpdateSelection(PointToClient(Cursor.Position));return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
}

internal sealed class Preview : Form {
    readonly Bitmap image;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=5500};
    internal Preview(Bitmap image){
        this.image=image;
        Text="Better Screenshot";FormBorderStyle=FormBorderStyle.FixedToolWindow;TopMost=true;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;Width=240;Height=165;
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(area.Right-Width-12,area.Bottom-Height-12);
        var picture=new PictureBox{Dock=DockStyle.Fill,Image=image,SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand};
        Controls.Add(picture);
        picture.Click+=(s,e)=>{new Editor(new Bitmap(image)).Show();Close();};
        timer.Tick+=(s,e)=>Close();timer.Start();
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override void Dispose(bool disposing){if(disposing){timer.Dispose();image.Dispose();}base.Dispose(disposing);}
}

internal sealed class Annotation {
    internal string Tool,Text;
    internal Color Ink=Color.OrangeRed;
    internal float Stroke=5;
    internal int Number;
    internal readonly List<PointF> Points=new List<PointF>();
    internal void Draw(Graphics g){
        if(Points.Count==0)return;
        var a=Points[0];var b=Points[Points.Count-1];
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
    readonly List<Annotation> annotations=new List<Annotation>();
    readonly Stack<Annotation> redo=new Stack<Annotation>();
    readonly ToolTip tips=new ToolTip();
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam);
    readonly Panel canvas=new CanvasPanel();
    string tool="Pen";
    Color ink=Color.OrangeRed;
    float stroke=5;
    readonly List<Button> toolButtons=new List<Button>();
    Annotation active;
    internal Editor(Bitmap image){
        this.image=image;Text="Screenshot Editor";Width=986;Height=900;KeyPreview=true;
        FormBorderStyle=FormBorderStyle.None;
        BackColor=Color.FromArgb(33,33,33);
        Resize+=(sender,e)=>RoundWindow();RoundWindow();
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",9);MinimumSize=new Size(650,390);
        var header=new Panel{Dock=DockStyle.Top,Height=98,BackColor=Color.FromArgb(237,238,240)};
        var caption=new Panel{Dock=DockStyle.Top,Height=28};
        caption.Paint+=(sender,e)=>e.Graphics.DrawLine(Pens.LightGray,0,27,caption.Width,27);
        var captionText=new Label{Dock=DockStyle.Fill,Text=Text,TextAlign=ContentAlignment.MiddleCenter,
            Font=new Font(Font,FontStyle.Bold),Padding=new Padding(68,0,0,0),ForeColor=Color.FromArgb(54,54,54)};
        MouseEventHandler drag=(sender,e)=>{
            if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}
        };
        captionText.MouseDown+=drag;
        captionText.DoubleClick+=(sender,e)=>ToggleMaximize();
        caption.Controls.Add(captionText);
        var lights=new FlowLayoutPanel{Dock=DockStyle.Left,Width=68,Padding=new Padding(10,8,0,0),WrapContents=false};
        lights.Controls.Add(ColorButton(Color.FromArgb(255,95,87),"Close",Close,12,8));
        lights.Controls.Add(ColorButton(Color.FromArgb(254,188,46),"Minimize",()=>WindowState=FormWindowState.Minimized,12,8));
        lights.Controls.Add(ColorButton(Color.FromArgb(40,200,64),"Zoom",ToggleMaximize,12,8));
        caption.Controls.Add(lights);
        var tools=new FlowLayoutPanel{Dock=DockStyle.Fill,Height=31,Padding=new Padding(10,3,0,0),WrapContents=false};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Right,Width=208,Height=34,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,3,6,0),WrapContents=false};
        actions.Controls.Add(ToolButton("Copy",Copy,true));
        actions.Controls.Add(ToolButton("Save…",Save,false));
        actions.Controls.Add(IconButton("↪","Redo",Redo));
        actions.Controls.Add(IconButton("↶","Undo",Undo));
        foreach(var entry in new[]{"↖|Pointer","✎|Pen","▱|Highlighter","╱|Line","↗|Arrow","□|Rectangle","○|Oval","Aa|Text","①|Step"}){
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
        custom.Paint+=(sender,e)=>{using(var brush=new SolidBrush(ink))e.Graphics.FillRectangle(brush,2,2,26,17);};
        palette.Controls.Add(custom);
        foreach(var width in new[]{2,5,9}){
            int selectedWidth=width;
            var weight=ToolButton(width==2?"Thin":width==5?"Medium":"Thick",()=>{
                stroke=selectedWidth;
                foreach(var c in palette.Controls.OfType<Button>()) if(c.Tag is int)c.Invalidate();
            },false);
            weight.Margin=new Padding(0);weight.Tag=selectedWidth;
            weight.Paint+=(sender,e)=>PaintPill(weight,e.Graphics,stroke==selectedWidth?Color.White:Color.FromArgb(222,223,227));
            palette.Controls.Add(weight);
        }
        var topRow=new Panel{Dock=DockStyle.Fill};topRow.Controls.Add(tools);topRow.Controls.Add(actions);
        header.Controls.Add(topRow);header.Controls.Add(palette);header.Controls.Add(caption);
        canvas.Dock=DockStyle.Fill;canvas.BackColor=Color.FromArgb(32,32,32);
        canvas.Paint+=(s,e)=>{
            var rect=ImageRect();
            e.Graphics.DrawImage(image,rect);
            var state=e.Graphics.Save();
            e.Graphics.TranslateTransform(rect.X,rect.Y);e.Graphics.ScaleTransform(rect.Width/image.Width,rect.Height/image.Height);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var op in annotations)op.Draw(e.Graphics);
            if(active!=null)active.Draw(e.Graphics);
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
            var p=ImagePoint(e.Location);
            if(active.Tool!="Pen" && active.Tool!="Highlighter" && active.Points.Count>1)active.Points[1]=p;else active.Points.Add(p);
            canvas.Invalidate();
        };
        canvas.MouseUp+=(s,e)=>{
            if(active==null)return;
            active.Points.Add(ImagePoint(e.Location));AddAnnotation(active);active=null;canvas.Capture=false;canvas.Invalidate();
        };
        Controls.Add(canvas);Controls.Add(header);
    }
    void RoundWindow(){
        if(WindowState==FormWindowState.Maximized){Region=null;return;}
        using(var path=Round(new Rectangle(0,0,Width,Height),13))Region=new Region(path);
    }
    static GraphicsPath Round(Rectangle r,int radius) {
        var path=new GraphicsPath();
        int d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        if(d<=1){path.AddRectangle(r);return path;}
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    void ToggleMaximize(){
        WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;
    }
    Button ColorButton(Color color,string label,Action action,int size,int gap){
        var b=new Button{Width=size,Height=size,BackColor=Color.FromArgb(238,239,241),FlatStyle=FlatStyle.Flat,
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
        g.Clear(Color.FromArgb(237,238,240));g.SmoothingMode=SmoothingMode.AntiAlias;
        if((string)button.Tag==tool || button.ClientRectangle.Contains(button.PointToClient(Cursor.Position))){
            using(var path=Round(Rectangle.Inflate(bounds,-1,-1),4))
                using(var brush=new SolidBrush((string)button.Tag==tool?Color.FromArgb(215,218,222):Color.FromArgb(227,228,231)))
                    g.FillPath(brush,path);
        }
        var state=g.Save();
        g.TranslateTransform((bounds.Width-16)/2f,(bounds.Height-16)/2f);
        using(var pen=new Pen(Color.FromArgb(61,62,65),1.25f)){
            switch(label){
                case "Pointer":g.DrawLines(pen,new[]{new Point(4,2),new Point(4,13),new Point(7,10),new Point(10,14),new Point(12,13),new Point(9,9),new Point(13,9),new Point(4,2)});break;
                case "Pen":g.DrawLines(pen,new[]{new Point(3,13),new Point(4,9),new Point(11,2),new Point(14,5),new Point(7,12),new Point(3,13)});break;
                case "Highlighter":g.DrawLines(pen,new[]{new Point(2,13),new Point(5,9),new Point(11,3),new Point(14,6),new Point(8,12),new Point(2,13)});break;
                case "Line":g.DrawLine(pen,3,13,13,3);break;
                case "Arrow":g.DrawLine(pen,3,13,13,3);g.DrawLines(pen,new[]{new Point(7,3),new Point(13,3),new Point(13,9)});break;
                case "Rectangle":g.DrawRectangle(pen,2,3,12,10);break;
                case "Oval":g.DrawEllipse(pen,2,2,12,12);break;
                case "Undo":
                case "Redo":
                    if(label=="Redo"){g.TranslateTransform(16,0);g.ScaleTransform(-1,1);}
                    g.DrawArc(pen,4,4,9,8,220,220);g.DrawLines(pen,new[]{new Point(6,2),new Point(3,5),new Point(7,6)});break;
                default:TextRenderer.DrawText(g,glyph,Font,new Rectangle(0,0,16,16),Color.FromArgb(61,62,65),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);break;
            }
        }
        g.Restore(state);
    }
    void PaintPill(Button button,Graphics g,Color surface){
        g.Clear(Color.FromArgb(237,238,240));g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(Rectangle.Inflate(button.ClientRectangle,-1,-1),5))
            using(var fill=new SolidBrush(surface))g.FillPath(fill,path);
        TextRenderer.DrawText(g,button.Text,Font,button.ClientRectangle,button.ForeColor,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }
    void AddAnnotation(Annotation annotation){annotations.Add(annotation);redo.Clear();canvas.Invalidate();}
    Button ToolButton(string label,Action action,bool primary){
        var b=new Button{Text=label,Height=23,Width=Math.Max(48,TextRenderer.MeasureText(label,Font).Width+14),AutoSize=false,FlatStyle=FlatStyle.Flat,Margin=new Padding(3,1,0,0),
            BackColor=primary?Color.FromArgb(0,113,237):Color.FromArgb(227,228,231),
            ForeColor=primary?Color.White:Color.FromArgb(29,35,43)};
        b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>action();
        b.Paint+=(sender,e)=>PaintPill(b,e.Graphics,primary?Color.FromArgb(0,113,237):Color.White);
        return b;
    }
    void UpdateToolButtons(){
        foreach(var button in toolButtons)button.Invalidate();
    }
    sealed class CanvasPanel:Panel{internal CanvasPanel(){DoubleBuffered=true;}}
    RectangleF ImageRect(){
        float scale=Math.Max(0,Math.Min((canvas.ClientSize.Width-46f)/image.Width,(canvas.ClientSize.Height-52f)/image.Height));
        float w=image.Width*scale,h=image.Height*scale;
        return new RectangleF((canvas.ClientSize.Width-w)/2,(canvas.ClientSize.Height-h)/2,w,h);
    }
    PointF ImagePoint(Point p){
        var r=ImageRect();
        return new PointF(Math.Max(0,Math.Min(image.Width,(p.X-r.X)*image.Width/r.Width)),
                          Math.Max(0,Math.Min(image.Height,(p.Y-r.Y)*image.Height/r.Height)));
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
        using(var g=Graphics.FromImage(result)){g.SmoothingMode=SmoothingMode.AntiAlias;foreach(var op in ops)op.Draw(g);}
        return result;
    }
    void Undo(){if(annotations.Count>0){redo.Push(annotations[annotations.Count-1]);annotations.RemoveAt(annotations.Count-1);canvas.Invalidate();}}
    void Redo(){if(redo.Count>0){annotations.Add(redo.Pop());canvas.Invalidate();}}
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
