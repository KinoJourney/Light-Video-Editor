using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Light {
    // Both the source editor and the output player use the same timeline geometry.
    internal sealed class MontageTrack : FrameworkElement {
        static readonly Brush Sky=Ink("#69CCFF"), Dark=Ink("#121519"), Base=Ink("#343D49"),
                              Shade=Ink("#C010151B"), Muted=Ink("#BDC7D4"), Overlap=Ink("#8D267399");
        static readonly Typeface Face=new Typeface("Segoe UI");
        static Brush Ink(string value) {
            var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }
        enum Drag {None,Scrub,Move,Left,Right}
        const double Pad=9,Top=15;
        readonly Dictionary<Source,Strip> images=new Dictionary<Source,Strip>();
        DrawingGroup stills;
        Size drawnSize;
        int selected=-1,held,hover=-1;
        double position,pressX,dragX;
        Drag drag;

        public MontageMap Map {get;private set;}
        public int NumberOffset {get;set;}
        public Action<double> Seek,Play;
        public Action<int> Cut;
        public Action<int,int> MoveClip;
        public Action<int,bool,double> Trim;
        bool Editable {get{return MoveClip!=null;}}
        double Span {get{return Math.Max(1,ActualWidth-2*Pad);}}
        double X(double time) {return Pad+time/Map.Length*Span;}
        double Time(double x) {return Math.Max(0,Math.Min(Map.Length,(x-Pad)*Map.Length/Span));}
        double Left(int i) {return X(i==0?0:Map.Join[i-1]);}
        double Right(int i) {return X(i==Map.Join.Length?Map.Length:Map.Join[i]);}
        static string Label(Clip c) {return c.Media.IsBlank?Ui.T("Чёрный экран","Black screen"):Path.GetFileName(c.Media.File);}

        public void Bind(MontageMap map,IDictionary<Source,Strip> strips) {
            if(Map!=map){Map=map;images.Clear();stills=null;}
            if(map!=null && strips!=null)foreach(var c in map.Clips) {
                Strip s,old;
                if(strips.TryGetValue(c.Media,out s) && s!=null && (!images.TryGetValue(c.Media,out old) || old!=s)) {
                    images[c.Media]=s;stills=null;
                }
            }
            if(stills==null)InvalidateVisual();
        }
        public void Position(int index,double seconds) {
            if(selected==index && position==seconds)return;
            selected=index;position=seconds;
            InvalidateVisual();
        }
        public void ScrubTo(double seconds) {
            if(Map!=null && Seek!=null)Seek(Math.Max(0,Math.Min(Map.Length,seconds)));
        }
        public void ActivateAt(double seconds) {
            ScrubTo(seconds);
            if(Map!=null && Play!=null)Play(Math.Max(0,Math.Min(Map.Length,seconds)));
        }
        public void OpenJoin(int index) {
            if(Map!=null && Cut!=null && index>=0 && index<Map.Join.Length)Cut(index);
        }
        FormattedText Text(string text,Brush brush,double maxWidth) {
            var f=new FormattedText(text,Tools.Inv,FlowDirection.LeftToRight,Face,11.5,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            f.MaxTextWidth=Math.Max(1,maxWidth);f.MaxLineCount=1;f.Trimming=TextTrimming.CharacterEllipsis;
            return f;
        }
        void DrawStills(DrawingContext dc,double bottom) {
            for(int i=0;i<Map.Clips.Length;i++){
                var c=Map.Clips[i];
                double l=Left(i),r=Right(i),w=r-l,h=bottom-Top;
                var bounds=new Rect(l,Top,w,h);
                dc.PushClip(new RectangleGeometry(bounds,3,3));
                dc.DrawRectangle(c.Media.IsBlank?Brushes.Black:Base,null,bounds);
                Strip strip;
                if(images.TryGetValue(c.Media,out strip) && strip.Frames!=null) {
                    int count=Math.Max(1,strip.Frames.PixelWidth/160);
                    int columns=Math.Max(1,(int)Math.Round(w/(h*1.78)));
                    double step=w/columns;
                    for(int j=0;j<columns;j++){
                        double time=Time(l+(j+0.5)*step);
                        double sourceTime=c.Media.Times[Map.SourceFrame(i,time)];
                        int k=Math.Min(count-1,(int)(sourceTime/c.Media.Duration*count));
                        var image=new ImageBrush(strip.Frames){Viewbox=new Rect((double)k/count,0,1.0/count,1),
                            ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.UniformToFill};
                        dc.DrawRectangle(image,null,new Rect(l+step*j,Top,step,h));
                    }
                }
                dc.DrawRectangle(Shade,null,new Rect(l,Top,w,19));
                if(w>23){
                    string title=(NumberOffset+i+1).ToString();
                    if(w>65)title+="   "+Label(c);
                    bool show=w>175;
                    double length=Map.End[i]-Map.Start[i];
                    string duration=length<60?Math.Round(length,2).ToString("0.##",Tools.Inv)+Ui.T(" с"," s"):Timeline.Clock(length,false);
                    if(c.Speed!=1)duration=Tools.N(c.Speed)+"×    "+duration;
                    var stamp=Text(duration,Muted,115);
                    double space=show?stamp.Width+12:0;
                    dc.DrawText(Text(title,Brushes.White,w-16-space),new Point(l+8,Top+1));
                    if(show)dc.DrawText(stamp,new Point(r-stamp.Width-8,Top+1));
                }
                dc.Pop();
            }
            for(int i=0;i<Map.Join.Length;i++){
                double x=X(Map.Join[i]),a=X(Map.Start[i+1]),z=X(Map.End[i]);
                if(z-a>=2){
                    dc.DrawRectangle(Overlap,null,new Rect(a,Top+19,z-a,bottom-Top-19));
                    dc.DrawLine(new Pen(Sky,1),new Point(a,bottom-1),new Point(z,Top+19));
                    dc.DrawLine(new Pen(Sky,1),new Point(a,Top+19),new Point(z,bottom-1));
                }
                dc.DrawLine(new Pen(Dark,2),new Point(x,Top),new Point(x,bottom));
            }
        }
        protected override void OnRender(DrawingContext dc) {
            if(Map==null || ActualWidth<=24 || ActualHeight<=36)return;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
            double bottom=ActualHeight-5;
            if(stills==null || drawnSize!=RenderSize){
                stills=new DrawingGroup();drawnSize=RenderSize;
                using(var layer=stills.Open())DrawStills(layer,bottom);
            }
            dc.DrawDrawing(stills);
            if(selected>=0 && selected<Map.Clips.Length){
                double l=Left(selected),r=Right(selected);
                dc.DrawRoundedRectangle(null,new Pen(Sky,1.7),new Rect(l,Top,r-l,bottom-Top),3,3);
                if(Editable && r-l>18)foreach(double x in new[]{l,r}){
                    double y=(bottom+Top+16)/2;
                    dc.DrawRoundedRectangle(Sky,null,new Rect(x-3.5,y-9,7,18),2,2);
                    dc.DrawLine(new Pen(Dark,1),new Point(x,y-5),new Point(x,y+5));
                }
            }
            for(int i=0;i<Map.Join.Length;i++) {
                var x=X(Map.Join[i]);
                var color=i==hover?Brushes.White:Map.End[i]>Map.Start[i+1]?Sky:Muted;
                dc.DrawRoundedRectangle(Dark,new Pen(color,1),new Rect(x-9,1,18,14),3,3);
                var glyph=new StreamGeometry();
                using(var path=glyph.Open()) {
                    path.BeginFigure(new Point(x-2.5,4),true,true);
                    path.LineTo(new Point(x+4,8),true,false);
                    path.LineTo(new Point(x-2.5,12),true,false);
                }
                dc.DrawGeometry(color,null,glyph);
            }
            double needle=X(position);
            dc.DrawLine(new Pen(Brushes.Black,3),new Point(needle,Top),new Point(needle,bottom));
            dc.DrawLine(new Pen(Brushes.White,1.5),new Point(needle,Top),new Point(needle,bottom));
            dc.DrawRoundedRectangle(Brushes.White,null,new Rect(needle-4,bottom-2,8,5),1,1);
            if(drag==Drag.Move || drag==Drag.Left || drag==Drag.Right){
                int target=Map.Locate(Time(dragX));
                double x=drag==Drag.Move?(target>held?Right(target):Left(target)):X(Time(dragX));
                dc.DrawLine(new Pen(Sky,3),new Point(x,Top),new Point(x,bottom));
            }
        }

        int Marker(Point p) {
            if(p.Y>Top+2)return -1;
            int hit=-1;double distance=11;
            for(int i=0;i<Map.Join.Length;i++){
                double delta=Math.Abs(X(Map.Join[i])-p.X);
                if(delta<distance){hit=i;distance=delta;}
            }
            return hit;
        }
        Drag Hit(Point p) {
            if(!Editable)return Drag.Scrub;
            if(selected>=0 && selected<Map.Clips.Length && p.Y>Top+15 && Right(selected)-Left(selected)>18){
                if(Math.Abs(p.X-Left(selected))<=7)return Drag.Left;
                if(Math.Abs(p.X-Right(selected))<=7)return Drag.Right;
            }
            return p.Y>=Top && p.Y<Top+19?Drag.Move:Drag.Scrub;
        }
        protected override void OnMouseDown(MouseButtonEventArgs e) {
            if(Map==null || e.ChangedButton!=MouseButton.Left)return;
            e.Handled=true;
            var p=e.GetPosition(this);
            int cut=Marker(p);
            if(cut>=0){OpenJoin(cut);return;}
            if(e.ClickCount==2){ActivateAt(Time(p.X));return;}
            drag=Hit(p);
            pressX=dragX=p.X;
            held=drag==Drag.Left || drag==Drag.Right?selected:Map.Locate(Time(p.X));
            CaptureMouse();
            if(drag==Drag.Scrub)ScrubTo(Time(p.X));
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            if(Map==null)return;
            var p=e.GetPosition(this);
            if(drag!=Drag.None){
                dragX=p.X;
                if(drag==Drag.Scrub)ScrubTo(Time(p.X));
                else InvalidateVisual();
                return;
            }
            int cut=Marker(p);
            if(cut!=hover){hover=cut;InvalidateVisual();}
            var mode=Hit(p);
            Cursor=cut>=0?Cursors.Hand:mode==Drag.Move?Cursors.SizeAll:mode==Drag.Scrub?Cursors.Hand:Cursors.SizeWE;
            string hint=cut>=0?(Editable?Ui.T("Просмотр стыка ","Preview cut "):Ui.T("К стыку ","Go to cut "))+(NumberOffset+cut+1)+" → "+(NumberOffset+cut+2):
                mode==Drag.Move?Ui.T("Перетащите заголовок, чтобы изменить порядок","Drag the title to reorder"):
                mode==Drag.Scrub?(Editable?Ui.T("Двойной щелчок — просмотр отсюда","Double-click to preview from here"):null):
                Ui.T("Потяните за край для обрезки","Drag the edge to trim");
            if((string)ToolTip!=hint)ToolTip=hint;
        }
        protected override void OnMouseLeave(MouseEventArgs e){hover=-1;InvalidateVisual();}
        protected override void OnMouseUp(MouseButtonEventArgs e) {
            if(!IsMouseCaptured || e.ChangedButton!=MouseButton.Left)return;
            double x=e.GetPosition(this).X;
            var mode=drag;
            ReleaseMouseCapture();
            if(Map==null || held>=Map.Clips.Length)return;
            if(mode==Drag.Move){
                int target=Map.Locate(Time(x));
                if(target==held || Math.Abs(x-pressX)<4)ScrubTo(Time(x));
                else MoveClip(held,target);
            } else if((mode==Drag.Left || mode==Drag.Right) && Math.Abs(x-pressX)>=2 && Trim!=null)
                Trim(held,mode==Drag.Left,(x-pressX)*Map.Length/Span);
        }
        protected override void OnLostMouseCapture(MouseEventArgs e){drag=Drag.None;InvalidateVisual();}
    }
}
