using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal static partial class Skydive
{
    // Shape comparison uses contrast only. No toolbar image is written to disk.
    internal static Bitmap MicSample(bool filled, bool foot, bool dark)
    {
        var image = new Bitmap(80,80);
        using (var g = Graphics.FromImage(image))
        using (var pen = new Pen(dark ? Color.White : Color.Black, 1.45f))
        using (var path = new GraphicsPath()) {
            g.Clear(dark ? Color.Black : Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(4,4);
            pen.StartCap = pen.EndCap = LineCap.Round;
            path.AddArc(7.7f,3,4.6f,4.6f,180,180);
            path.AddArc(7.7f,7.7f,4.6f,4.6f,0,180);
            path.CloseFigure();
            if (filled) g.FillPath(dark ? Brushes.White : Brushes.Black,path);
            g.DrawPath(pen,path);
            g.DrawArc(pen,5,4.8f,10,10,0,180);
            g.DrawLine(pen,10,14.8f,10,17);
            if (foot) g.DrawLine(pen,7.8f,17,12.2f,17);
        }
        return image;
    }

    static double[] Normalize(double[] values)
    {
        double mean=0, sum=0;
        foreach (var v in values) mean+=v;
        mean/=values.Length;
        for(int i=0;i<values.Length;i++) {
            values[i]-=mean;
            sum+=values[i]*values[i];
        }
        sum=Math.Sqrt(sum);
        if (sum < 12*16) return null;
        for(int i=0;i<values.Length;i++) values[i]/=sum;
        return values;
    }
    static double[] Template(Bitmap icon)
    {
        var v = new double[256];
        for(int y=0;y<16;y++) for(int x=0;x<16;x++) {
            int px = (int)((x+.5)*icon.Width/16), py = (int)((y+.5)*icon.Height/16);
            v[y*16+x]=icon.GetPixel(px,py).G;
        }
        return Normalize(v);
    }
    internal const double MinimumIconScore = .76;
    // The compact launcher is 285 by 81 DIP including the transparent
    // shadow. Its 24 DIP button is centered in the right-hand end cap.
    internal static double Threshold(double width,double height,double right,double bottom)
    {
        if (Math.Abs(width-285)<=3 && Math.Abs(height-81)<=3 &&
            Math.Abs(right-40.5)<=7 && Math.Abs(bottom-40.5)<=5)
            return .68;
        return MinimumIconScore;
    }
    static readonly string customPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"microfoon-vorm.dat");
    static volatile double[] calibrated = ReadCalibration();
    static double[] ReadCalibration()
    {
        try {
            if(!File.Exists(customPath)) return null;
            var bytes=File.ReadAllBytes(customPath);
            if(bytes.Length!=256) return null;
            var values=new double[256];
            for(int i=0;i<256;i++) values[i]=bytes[i];
            return Normalize(values);
        } catch(IOException){return null;} catch(UnauthorizedAccessException){return null;}
    }
    static readonly List<double[]> shapes = MakeShapes();
    static List<double[]> MakeShapes()
    {
        var result = new List<double[]>();
        foreach (bool fill in new[]{false,true}) foreach (bool foot in new[]{false,true})
            using(var icon = MicSample(fill,foot,true)) result.Add(Template(icon));
        return result;
    }
    internal static double Locate(Bitmap tile, double scale, out Point location)
    {
        int w=tile.Width, h=tile.Height;
        location = Point.Empty;
        var data=tile.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        var bytes=new byte[data.Stride*h];
        try { Marshal.Copy(data.Scan0,bytes,0,bytes.Length); }
        finally { tile.UnlockBits(data); }
        var lum = new int[w*h];
        for(int i=0;i<lum.Length;i++) lum[i]=(bytes[i*4]+2*bytes[i*4+1]+bytes[i*4+2])/4;
        var vector=new double[256];
        double best=0, second=0;
        var offsets=new int[256];
        var custom=calibrated;
        var samples = new List<double[]>(shapes);
        if(custom!=null) samples.Add(custom);
        foreach(double nominal in new[]{20.0,17.5,22.5,19.0,21.0}) {
            double extent=scale*nominal;
            int edge=(int)Math.Ceiling(extent/2);
            for(int i=0;i<256;i++) offsets[i]=(int)Math.Round(((i%16-7.5)*extent/16)-.5)
                + w*(int)Math.Round(((i/16-7.5)*extent/16)-.5);
            for(int y=edge;y<h-edge;y++) for(int x=edge;x<w-edge;x++) {
                int center=y*w+x;
                double sum=0,sq=0;
                for(int i=0;i<256;i++) {
                    int l=lum[center+offsets[i]];
                    sum+=l; sq+=l*l; vector[i]=l;
                }
                double variance=sq-sum*sum/256;
                if(variance<12*12*256) continue;
                double norm=Math.Sqrt(variance);
                foreach(var shape in samples) {
                    double dot=0;
                    for(int i=0;i<256;i++) dot+=shape[i]*vector[i];
                    double similarity=Math.Abs(dot)/norm;
                    bool far=Math.Abs(x-location.X)>scale*9 || Math.Abs(y-location.Y)>scale*9;
                    if(similarity>best) {
                        if(far) second=best;
                        best=similarity;
                        location=new Point(x,y);
                    } else if(far && similarity>second) second=similarity;
                }
            }
        }
        return second>=.67 && second>best-.06 ? 0 : best;
    }

    [StructLayout(LayoutKind.Sequential)] struct Box { public int left,top,right,bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box r);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint mode);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", EntryPoint="SendInput", SetLastError=true)]
    static extern uint SendMouse(uint n, MouseInput[] data, int size);
    [StructLayout(LayoutKind.Explicit, Size=40)]
    struct MouseInput {
        [FieldOffset(8)] internal int x;
        [FieldOffset(12)] internal int y;
        [FieldOffset(20)] internal uint flags;
    }

    // SendInput addresses the virtual desktop in 65536 units per axis.
    // Aim at the pixel center, including on monitors left of or above the primary.
    internal static int AbsoluteAxis(int pixel, int origin, int extent)
    {
        long offset=(long)pixel-origin;
        if(extent<=0 || extent>65536 || offset<0 || offset>=extent) return -1;
        return (int)(((2*offset+1)*32768+(extent-1)/2)/extent);
    }
    static bool MoveToIcon(Point at, CancellationToken token, out string reason)
    {
        reason="pointer position unavailable";
        Point p;
        if(!GetCursorPos(out p)) return false;
        if(p==at) return true;
        int x=AbsoluteAxis(at.X,GetSystemMetrics(76),GetSystemMetrics(78));
        int y=AbsoluteAxis(at.Y,GetSystemMetrics(77),GetSystemMetrics(79));
        if(x<0 || y<0) { reason="icon outside addressable desktop"; return false; }
        const uint move=1, virtualDesktop=0x4000, absolute=0x8000;
        var input=new MouseInput { x=x, y=y, flags=move|virtualDesktop|absolute };
        if(token.IsCancellationRequested || !Unlocked()) return false;
        if(SendMouse(1,new[]{input},40)!=1) {
            reason="Windows did not accept pointer movement (error "+Marshal.GetLastWin32Error()+")";
            return false;
        }
        // Input delivery can be asynchronous. Never click based on the return value alone.
        for(int i=0;i<10 && !token.WaitHandle.WaitOne(12);i++)
            if(GetCursorPos(out p) && p==at) return true;
        reason="pointer did not reach the icon";
        return false;
    }

    static bool Hit(IntPtr root, Point at, HashSet<int> ids)
    {
        return HitStatus(root,at,ids)=="";
    }
    static string HitStatus(IntPtr root, Point at, HashSet<int> ids)
    {
        var hit=WindowFromPoint(at);
        if (hit==IntPtr.Zero || root==IntPtr.Zero) return "no target window";
        int pid, expected;
        GetWindowThreadProcessId(hit,out pid);
        GetWindowThreadProcessId(root,out expected);
        if (!ids.Contains(expected) || pid!=expected) return "target belongs to another process";
        if (GetAncestor(hit,2)==root) return "";
        // The compact composer has a separate Skydive input layer. Both
        // surfaces must belong to the verified PID and cover the icon.
        Box a,b;
        if (!GetWindowRect(root,out a) || !GetWindowRect(hit,out b) ||
            !IsWindowVisible(root) || !IsWindowVisible(hit) ||
            !Rectangle.FromLTRB(a.left,a.top,a.right,a.bottom).Contains(at) ||
            !Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom).Contains(at))
            return "input layer moved";
        return "";
    }
    static Bitmap Grab(Rectangle area)
    {
        var tile=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppArgb);
        try {
            using(var g=Graphics.FromImage(tile))
                g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
            return tile;
        } catch { tile.Dispose(); throw; }
    }
    static Rectangle Toolbar(IntPtr h,out double scale,out string size)
    {
        Box r;
        scale=GetDpiForWindow(h)/96.0;
        size="";
        if(!GetWindowRect(h,out r) || scale<1 || scale>4) return Rectangle.Empty;
        double width=(r.right-r.left)/scale,height=(r.bottom-r.top)/scale;
        size=Math.Round(width)+"x"+Math.Round(height);
        if(width<32 || height<24 || width>1100 || height>680) return Rectangle.Empty;
        return Rectangle.FromLTRB(Math.Max(r.left,r.right-(int)(99*scale)),
            Math.Max(r.top,r.bottom-(int)(85*scale)),r.right,r.bottom);
    }
    internal static string Teach()
    {
        var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var ids=Running();
            Point p;
            if (!Unlocked() || !GetCursorPos(out p) || Streaming(ids)) return "End any active conversation before calibrating.";
            var h=GetAncestor(WindowFromPoint(p),2);
            if (!Hit(h,p,ids)) return "Point at the Skydive microphone icon.";
            double scale;
            string size;
            var toolbar=Toolbar(h,out scale,out size);
            if(!toolbar.Contains(p)) return "Point at the microphone on the right of the Skydive bar.";
            int half=(int)Math.Round(10*scale);
            using(var tile=Grab(new Rectangle(p.X-half,p.Y-half,half*2,half*2))) {
                var shape=Template(tile);
                if (shape==null) return "No icon detected. Point at the center of the microphone icon.";
                var bytes=new byte[256];
                for(int i=0;i<256;i++) bytes[i]=(byte)Math.Min(255,Math.Max(0,128+shape[i]*750));
                if (!Hit(h,p,ids)) return "The window moved. Try again.";
                File.WriteAllBytes(customPath,bytes);
                calibrated=ReadCalibration();
                return "Icon saved. Close the bar and say ‘Hey Skydive’.";
            }
        } catch (Exception) {return "Could not calibrate the microphone icon.";}
        finally { SetThreadDpiAwarenessContext(previous); }
    }
    enum IconResult { Retry, Observe, Clicked }
    static IconResult IconFallback(HashSet<int> ids, CancellationToken token, Action<string> trace, out string reason)
    {
        reason="Skydive bar not found";
        if(ids.Count!=1 || token.IsCancellationRequested || !Unlocked()) return IconResult.Retry;
        var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var windows=new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr data) {
                int pid;
                GetWindowThreadProcessId(h,out pid);
                if(ids.Contains(pid) && IsWindowVisible(h) && !IsIconic(h)) windows.Add(h);
                return true;
            },IntPtr.Zero);
            string sizes="";
            double best=0, required=MinimumIconScore;
            string offset="";
            Point at=Point.Empty;
            IntPtr target=IntPtr.Zero;
            foreach(var h in windows) {
                if(token.IsCancellationRequested) return IconResult.Retry;
                double scale; string size;
                var area=Toolbar(h,out scale,out size);
                if(sizes.Length<72 && size!="") sizes+=" "+size;
                if(area.IsEmpty) continue;
                Point match;
                double score;
                using(var tile=Grab(area)) score=Locate(tile,scale,out match);
                Box bounds;
                if(!GetWindowRect(h,out bounds)) continue;
                double right=(area.Width-match.X)/scale, bottom=(area.Height-match.Y)/scale;
                double limit=Threshold((bounds.right-bounds.left)/scale,(bounds.bottom-bounds.top)/scale,right,bottom);
                if(score>best) {
                    best=score;
                    offset=" @"+Math.Round(right)+","+Math.Round(bottom);
                }
                if(score<limit) continue;
                match.Offset(area.Location);
                string obstruction=HitStatus(h,match,ids);
                if(obstruction!="") {offset+=" "+obstruction;continue;}
                if(target!=IntPtr.Zero) { reason="multiple matching icons"; return IconResult.Retry; }
                target=h;
                at=match;
                required=limit;
            }
            if(target==IntPtr.Zero) { reason="icon match "+best.ToString("P1")+offset+sizes; return IconResult.Retry; }
            Box initial, final;
            if(!GetWindowRect(target,out initial)) return IconResult.Retry;
            double dpi=GetDpiForWindow(target)/96.0;
            if(dpi<1 || dpi>4) return IconResult.Retry;
            trace("Skydive bar found. Display scale "+dpi.ToString("P0")+", icon center in window pixels "+
                (at.X-initial.left)+","+(at.Y-initial.top)+", window "+(initial.right-initial.left)+"x"+(initial.bottom-initial.top));
            if(token.WaitHandle.WaitOne(230) || !Hit(target,at,ids) || !GetWindowRect(target,out final)
                || !initial.Equals(final) || GetDpiForWindow(target)/96.0!=dpi) {
                reason="bar has not settled"; return IconResult.Retry;
            }
            if(!SameIcon(at,dpi,required)) {reason="icon moved";return IconResult.Retry;}
            try { return ClickIcon(target,at,ids,token,required,trace,out reason); }
            catch(System.ComponentModel.Win32Exception) {reason="lost sight of the button"; return IconResult.Observe;}
        } catch(System.ComponentModel.Win32Exception) {reason="could not read the bar"; return IconResult.Retry;}
        finally { SetThreadDpiAwarenessContext(previous); }
    }
    static bool SameIcon(Point at,double dpi,double minimum)
    {
        int r=(int)Math.Ceiling(15*dpi);
        using(var tile=Grab(new Rectangle(at.X-r,at.Y-r,r*2,r*2))) {
            Point p;
            return Locate(tile,dpi,out p)>=minimum && Math.Abs(p.X-r)<=2 && Math.Abs(p.Y-r)<=2;
        }
    }
    internal static bool PressAndRelease(Func<bool> down, Action hold, Func<bool> up)
    {
        if(!down()) return false;
        bool released=false;
        try { hold(); }
        finally { released=up(); }
        return released;
    }
    static bool InputFree()
    {
        foreach(int key in new[]{1,2,4,5,6,16,17,18,91,92}) if(GetAsyncKeyState(key)<0) return false;
        return true;
    }
    static IconResult ClickIcon(IntPtr h, Point at, HashSet<int> ids, CancellationToken token, double minimum, Action<string> trace,out string reason)
    {
        reason="button unavailable";
        Point current;
        if (!Hit(h,at,ids) || !Unlocked() || token.IsCancellationRequested) return IconResult.Retry;
        if (!InputFree()) { reason="mouse button or modifier held"; return IconResult.Observe; }
        double dpi=GetDpiForWindow(h)/96.0;
        if (dpi<1 || dpi>4 || !IsWindowEnabled(WindowFromPoint(at))) return IconResult.Retry;
        if (Streaming(ids)) { reason="microphone already active"; return IconResult.Observe; }

        // After moving the pointer, only observe this launch. Retrying can
        // fight the user or toggle a voice session that is still connecting.
        if (!MoveToIcon(at,token,out reason)) return IconResult.Observe;
        reason="pointer or button changed";
        if(token.WaitHandle.WaitOne(240) || !GetCursorPos(out current) || current!=at ||
            !Hit(h,at,ids) || !Unlocked()) return IconResult.Observe;
        if(!SameIcon(at,dpi,minimum)) { reason="button changed on hover"; return IconResult.Observe; }
        if(Streaming(ids)) { reason="microphone started on hover"; return IconResult.Observe; }
        trace("Button stable, pointer over icon, Skydive microphone inactive");
        if(!InputFree() || !GetCursorPos(out current) || current!=at || !Hit(h,at,ids) ||
            GetDpiForWindow(h)/96.0!=dpi || !IsWindowEnabled(WindowFromPoint(at)) ||
            !Unlocked() || token.IsCancellationRequested) return IconResult.Observe;
        var press=new[]{new MouseInput{flags=2}};
        var release=new[]{new MouseInput{flags=4}};
        bool downSeen=false;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        bool sent=PressAndRelease(
            delegate { return SendMouse(1,press,40)==1; },
            delegate {
                // Allow separate input/render cycles for press and release.
                Thread.Sleep(60);
                downSeen=GetAsyncKeyState(1)<0;
                Thread.Sleep(65);
            },
            delegate { return SendMouse(1,release,40)==1 || SendMouse(1,release,40)==1; });
        if(!sent) { reason="Windows did not accept the click"; return IconResult.Observe; }
        reason=(downSeen ? "mouse button pressed and released" : "mouse press not detected")+" ("+timer.ElapsedMilliseconds+" ms)";
        return IconResult.Clicked;
    }
}
