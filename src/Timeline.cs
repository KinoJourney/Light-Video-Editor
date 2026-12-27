using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;

namespace Light {
    internal class Timeline : FrameworkElement {
        static readonly SolidColorBrush Blue=Brush("#69CCFF"), Dark=Brush("#151619"), Muted=Brush("#CBD1D9"), Shade=Brush("#A8090B10"), Track=Brush("#282B31");
        static SolidColorBrush Brush(string hex) {
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;
        }
        static readonly Pen Sky=new Pen(Blue,2), Light=new Pen(Brushes.White,1.5), Grey=new Pen(Brush("#818893"),1);
        static readonly Typeface Face=new Typeface("Segoe UI");
        const double Pad=17, Top=46;
        double zoom=1, offset, held, start, duration;
        Clip clip;
        Strip strip;
        int pin=-1;
        enum Drag {None,Left,Right,Slide,Range,Seek}
        Drag drag;
        bool moved;
        public Action<int> Seek;
        public Action Remember;
        double Span {get{return clip.Media.Duration/zoom;}}
        double Scale {get{return Math.Max(1,ActualWidth-2*Pad)/Span;}}
        double X(double time) {return Pad+(time-offset)*Scale;}
        double Time(double x) {return Math.Max(0,Math.Min(clip.Media.Duration,offset+(x-Pad)/Scale));}
        public static string Clock(double t,bool full=true) {
            long ms=(long)Math.Round(t*1000);
            return (ms/60000).ToString("00")+":"+((ms/1000)%60).ToString("00")+(full?"."+(ms%1000).ToString("000"):"");
        }
        public void Bind(Clip c,Strip s) {clip=c;strip=s;zoom=1;offset=0;drag=Drag.None;pin=-1;ToolTip=null;InvalidateVisual();}
        public void Images(Strip s) {strip=s;InvalidateVisual();}
        public void Follow() {
            if(clip!=null && drag==Drag.None && (clip.Position<offset || clip.Position>offset+Span))
                offset=Math.Max(0,Math.Min(clip.Media.Duration-Span,clip.Position-Span*0.2));
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,b=ActualHeight-7;
            if(w<80 || b<Top+10) return;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,ActualHeight));
            if(clip==null) {
                for(int i=0;i<60;i++){
                    var x=Pad+(w-Pad*2)*i/59;
                    dc.DrawLine(Grey,new Point(x,37),new Point(x,i%5==0?27:33));
                }
                dc.DrawRoundedRectangle(Dark,null,new Rect(Pad,Top,w-Pad*2,b-Top),4,4);
                return;
            }
            var m=clip.Media;
            double step=0.01;
            foreach(double n in new double[]{0.01,0.02,0.05,0.1,0.2,0.5,1,2,5,10,15,30,60,120,300,600,1200,3600,7200,14400,86400}){
                step=n;if(n*Scale>=92)break;
            }
            for(long i=(long)Math.Ceiling(5*offset/step);i*step/5<=offset+Span+0.00001;i++){
                double t=i*step/5,x=X(t);
                if(i%5==0){
                    var label=new FormattedText(Clock(t,step<1),Tools.Inv,FlowDirection.LeftToRight,Face,12,Muted,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(label,new Point(Math.Max(0,Math.Min(w-label.Width,x-label.Width/2)),2));
                }
                dc.DrawLine(Grey,new Point(x,38),new Point(x,i%5==0?27:33));
            }
            double a=X(clip.Start),z=X(clip.End),r=w-Pad;
            Rect track=new Rect(Pad,Top,r-Pad,b-Top);
            dc.PushClip(new RectangleGeometry(track,4,4));
            dc.DrawRectangle(Dark,null,track);
            double wave=m.Audio?22:0;
            if(strip!=null && strip.Frames!=null) {
                double n=strip.Frames.PixelWidth/160;
                // Keep thumbnail aspect constant when zooming. Repeat the nearest still at high zoom.
                double tile=Math.Max(48,(b-Top-wave)*1.78);
                int cols=(int)Math.Ceiling((r-Pad)/tile);
                tile=(r-Pad)/cols;
                for(int i=0;i<cols;i++){
                    int k=(int)Math.Min(n-1,Math.Floor(Time(Pad+tile*(i+0.5))/m.Duration*n));
                    var image=new ImageBrush(strip.Frames){Viewbox=new Rect(k/n,0,1/n,1),ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.UniformToFill};
                    dc.DrawRectangle(image,null,new Rect(Pad+i*tile,Top,tile-1,b-Top-wave));
                }
            } else dc.DrawRectangle(m.IsBlank?Brushes.Black:Track,null,track);
            if(wave>0 && strip!=null && strip.Wave!=null) {
                var image=new ImageBrush(strip.Wave){Viewbox=new Rect(offset/m.Duration,0,1/zoom,1),ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
                dc.DrawRectangle(image,null,new Rect(Pad,b-wave+1,r-Pad,wave-2));
            }
            if(a>Pad) dc.DrawRectangle(Shade,null,new Rect(Pad,Top,Math.Min(r,a)-Pad,b-Top));
            if(z<r) dc.DrawRectangle(Shade,null,new Rect(Math.Max(Pad,z),Top,r-Math.Max(Pad,z),b-Top));
            dc.DrawRectangle(null,Sky,new Rect(a,Top+1,z-a,b-Top-2));
            dc.Pop();
            foreach(double x in new[]{a,z}) if(x>=Pad-0.01 && x<=r+0.01) {
                dc.DrawRoundedRectangle(Blue,null,new Rect(x-7,Top,14,b-Top),4,4);
                var center=(Top+b)/2;var pen=new Pen(Dark,1.5);
                foreach(var dx in new[]{-1.6,1.6}) dc.DrawLine(pen,new Point(x+dx,center-7),new Point(x+dx,center+7));
            }
            double pos=X(clip.Position);
            if(pos>=Pad && pos<=r) {
                dc.DrawLine(Light,new Point(pos,34),new Point(pos,b+3));
                Polygon(dc,Brushes.White,pos,30,7,10);
            }
            foreach(int frame in m.Pins) {
                double x=X(m.Times[frame]);if(x<Pad || x>r) continue;
                dc.DrawRoundedRectangle(Blue,null,new Rect(x-6,21,12,10),2,2);
                Polygon(dc,Blue,x,30,6,6);
                dc.DrawLine(Sky,new Point(x,36),new Point(x,Top));
            }
        }
        static void Polygon(DrawingContext dc,Brush fill,double x,double y,double dx,double dy){
            var g=new StreamGeometry();
            using(var c=g.Open()){
                c.BeginFigure(new Point(x-dx,y),true,true);
                c.LineTo(new Point(x+dx,y),true,false); c.LineTo(new Point(x,y+dy),true,false);
            }
            dc.DrawGeometry(fill,null,g);
        }
        int Pin(Point p) {
            if(p.Y<16 || p.Y>=Top)return -1;
            double near=10;int best=-1;
            foreach(int i in clip.Media.Pins) {
                var dist=Math.Abs(X(clip.Media.Times[i])-p.X);
                if(dist<near){best=i;near=dist;}
            }
            return best;
        }
        double Snap(double t) {
            if((Keyboard.Modifiers & ModifierKeys.Shift)!=0) return t;
            int k=Pin(new Point(X(t),25));
            return k<0?t:clip.Media.Times[k];
        }
        Drag Hit(Point p){
            if(p.Y<Top) return Drag.Seek;
            double l=X(clip.Start),r=X(clip.End),a=Math.Abs(p.X-l),b=Math.Abs(p.X-r);
            if(Math.Min(a,b)<10) return a<=b?Drag.Left:Drag.Right;
            if((Keyboard.Modifiers & ModifierKeys.Control)==0 && p.X>l && p.X<r && (clip.In!=0 || clip.Out!=clip.Media.Count)) return Drag.Slide;
            return Drag.Range;
        }
        protected override void OnMouseDown(MouseButtonEventArgs e) {
            if(clip==null)return;
            var p=e.GetPosition(this);
            int k=Pin(p);
            if(k>=0) {
                if(e.ChangedButton==MouseButton.Right) {Remember();clip.Media.Pins.Remove(k);InvalidateVisual();}
                else Seek(k);
                return;
            }
            if(e.ChangedButton!=MouseButton.Left)return;
            if(e.ClickCount==2 && p.Y<Top){zoom=1;offset=0;InvalidateVisual();return;}
            drag=Hit(p);held=Time(p.X);start=clip.Start;duration=clip.Length;
            moved=false;
            CaptureMouse();
            Seek(clip.Media.Nearest(held));
        }
        protected override void OnLostMouseCapture(MouseEventArgs e){drag=Drag.None;}
        protected override void OnMouseUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
        protected override void OnMouseMove(MouseEventArgs e){
            if(clip==null)return;
            var p=e.GetPosition(this);var m=clip.Media;
            if(drag==Drag.None) {
                var mode=Hit(p); int k=Pin(p);
                if(k!=pin){pin=k;ToolTip=k>=0?Clock(m.Times[k]):null;}
                Cursor=k>=0?Cursors.Hand:mode==Drag.Left||mode==Drag.Right?Cursors.SizeWE:mode==Drag.Slide?Cursors.SizeAll:Cursors.Cross;
                return;
            }
            double t=Time(p.X);
            int f=m.Nearest(Snap(t));
            if(drag==Drag.Seek){Seek(m.Nearest(t));return;}
            if(!moved) {
                if(Math.Abs(held-t)*Scale<2)return;
                Remember();moved=true;
            }
            if(drag==Drag.Left){clip.Set(Math.Min(clip.Out-1,f),clip.Out);f=clip.In;}
            if(drag==Drag.Right){clip.Set(clip.In,f);f=clip.Out-1;}
            if(drag==Drag.Range) {
                int from=m.Nearest(Snap(held));clip.Set(Math.Min(f,from),Math.Max(f,from));
                f=f>=from?clip.Out-1:clip.In;
            }
            if(drag==Drag.Slide) {
                double a=start+t-held,s=Snap(a);
                if(s==a)s=Snap(a+duration)-duration;
                clip.Slide(s,duration);f=clip.In;
            }
            Seek(f);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e) {
            if(clip==null)return;
            double x=e.GetPosition(this).X,t=Time(x);
            zoom=Math.Max(1,Math.Min(clip.Media.Duration*4,zoom*(e.Delta>0?1.35:1/1.35)));
            offset=Math.Max(0,Math.Min(clip.Media.Duration-Span,t-(x-Pad)/Scale));
            InvalidateVisual(); e.Handled=true;
        }
    }
}
