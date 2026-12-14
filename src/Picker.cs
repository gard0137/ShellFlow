using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FlowShell {
    partial class Studio {
        [StructLayout(LayoutKind.Sequential)] struct Pixel { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Pixel p);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int idx);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int idx,int val);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        bool picking, inspecting;
        int pickSession;
        HwndSource host;
        Window outline, banner;
        TextBlock description;
        DispatcherTimer timer;
        Step current;
        Rect hoverBounds;
        class Match { public Step Step; public Rect Rect; }
        // Inspect only an accessible ancestor with an action we can replay.
        static Match Inspect(AutomationElement element) {
            var walker=TreeWalker.ControlViewWalker;
            AutomationElement target=null, top=null;
            string kind="";
            for (int i=0;i<32 && element!=null && !element.Equals(AutomationElement.RootElement);i++) {
                var info=element.Current;
                if (info.IsPassword) return null;
                top=element;
                object pattern;
                if (element.TryGetCurrentPattern(GridPattern.Pattern,out pattern) && kind!="Text") {
                    target=element; kind="Table";
                } else if (target==null && info.ControlType==ControlType.Edit &&
                           element.TryGetCurrentPattern(ValuePattern.Pattern,out pattern) && !((ValuePattern)pattern).Current.IsReadOnly) {
                    target=element; kind="Text";
                } else if (target==null && (element.TryGetCurrentPattern(InvokePattern.Pattern,out pattern) ||
                           element.TryGetCurrentPattern(TogglePattern.Pattern,out pattern) ||
                           element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern))) {
                    target=element; kind="Click";
                }
                element=walker.GetParent(element);
            }
            if(target==null || top==null || string.IsNullOrWhiteSpace(top.Current.Name)) return null;
            var data=target.Current;
            bool useId=!string.IsNullOrEmpty(data.AutomationId);
            string id=useId?data.AutomationId:data.Name;
            if (string.IsNullOrWhiteSpace(id) || data.BoundingRectangle.IsEmpty) return null;
            return new Match { Rect=data.BoundingRectangle, Step=new Step(kind,id,kind=="Table"?"rows":"") {
                Window=top.Current.Name, Selector=useId?"Id":"Name" } };
        }
        Window Overlay(UIElement content) {
            var w = new Window {WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                Topmost=true, ShowActivated=false, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
                Focusable=false,IsHitTestVisible=false, Content=content,Width=1,Height=1,Left=-10000,Top=-10000};
            w.Show();
            var h=new WindowInteropHelper(w).Handle;
            SetWindowLong(h,-20,GetWindowLong(h,-20)|0x20|0x08000000);
            return w;
        }
        void Pick() {
            if (!Apply()) return;
            host=(HwndSource)PresentationSource.FromVisual(ui);
            if (!RegisterHotKey(host.Handle,110,0x4000,0x77) || !RegisterHotKey(host.Handle,111,0x4000,0x1B)) {
                UnregisterHotKey(host.Handle,110); Error("F8 or Escape is in use by another app."); return;
            }
            host.AddHook(HotKey);
            picking=true; pickSession++; current=null;
            Refresh();
            outline=Overlay(new Border {BorderBrush=Color("#6944FF"), BorderThickness=new Thickness(3), Background=Color("#186944FF")});
            description=Label("Point at a field, button or table",13,"#C6D9FF");
            var panel=new StackPanel();
            panel.Children.Add(Label("FlowShell    /    F8 to select    ·    Esc to cancel",14,"White",true));
            panel.Children.Add(description);
            banner=Overlay(new Border{CornerRadius=new CornerRadius(9), Background=Color("#16243D"), Padding=new Thickness(16,10,16,10),Child=panel});
            banner.Width=390; banner.Height=66; banner.Left=SystemParameters.WorkArea.Left+16;banner.Top=SystemParameters.WorkArea.Top+16;
            timer=new DispatcherTimer{ Interval=TimeSpan.FromMilliseconds(120) };
            timer.Tick+=Hover; timer.Start();
            Status("Point at a control and press F8. Escape cancels.");
        }
        async void Hover(object sender, EventArgs e) {
            if (!picking || inspecting) return;
            int session=pickSession;
            inspecting=true;
            Pixel p; GetCursorPos(out p);
            Match match=null;
            try { match=await Task.Run(delegate { return Inspect(AutomationElement.FromPoint(new Point(p.X,p.Y))); }); }
            catch(Exception) { /* controls may disappear during inspection */ }
            finally { inspecting=false; }
            if (!picking || session!=pickSession) return;
            current=match==null?null:match.Step;
            hoverBounds=match==null ? Rect.Empty : match.Rect;
            if (match==null) {
                outline.Hide(); description.Text="Point at a supported field, button or table"; return;
            }
            description.Text=current.Label+"    /    "+current.Target+"    /    "+current.Window;
            var rect=match.Rect;
            outline.Show();
            SetWindowPos(new WindowInteropHelper(outline).Handle,new IntPtr(-1),(int)rect.X,(int)rect.Y,(int)rect.Width,(int)rect.Height,0x10);
        }
        IntPtr HotKey(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
            if (msg==0x0312 && picking && (wp.ToInt32()==110 || wp.ToInt32()==111)) {
                handled=true;
                Pixel point; GetCursorPos(out point);
                if (wp.ToInt32()==110 && (current==null || !hoverBounds.Contains(new Point(point.X,point.Y)))) {
                    description.Text="Wait for the outline or try another control."; return IntPtr.Zero;
                }
                var chosen=wp.ToInt32()==110 ? current : null;
                EndPick();
                ui.Dispatcher.BeginInvoke(new Action(delegate {
                    if (ui.WindowState==WindowState.Minimized) ui.WindowState=WindowState.Normal;
                    ui.Activate();
                    if(chosen!=null) Edit(chosen,steps.Count,false);
                }));
            }
            return IntPtr.Zero;
        }
        void EndPick() {
            timer.Stop(); picking=false; host.RemoveHook(HotKey);
            UnregisterHotKey(host.Handle,110); UnregisterHotKey(host.Handle,111);
            outline.Close(); banner.Close(); Refresh(); Status("Picker closed.");
        }
    }
}
