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

namespace ShellFlow {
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
        internal class Match { public Step Step; public Rect Rect; public AutomationElement Window; public string Title; }
        Match hoverMatch;

        Action<Step> onPick;
        string wanted;
        internal static Match Inspect(AutomationElement element,string request=null) {
            var walker=TreeWalker.ControlViewWalker;
            AutomationElement target=null,top=null;
            string kind="",item="";
            for(int i=0;i<48 && element!=null && !element.Equals(AutomationElement.RootElement);i++) {
                var info=element.Current;
                if(info.IsPassword) return null;
                top=element;
                object pattern;
                if(info.ControlType==ControlType.ListItem && item.Length==0) item=info.Name;
                bool list=info.ControlType==ControlType.List || info.ControlType==ControlType.ComboBox || info.ControlType==ControlType.Tab;
                if((request==null || request=="Table") && element.TryGetCurrentPattern(GridPattern.Pattern,out pattern)) {
                    target=element;kind="Table";
                } else if(list && (request==null || request=="Select" || request=="Items" || request=="Selection") && kind!="Table") {
                    target=element;kind="Select";
                } else if(kind=="" || kind=="GetText") {
                    if(info.ControlType==ControlType.Edit && element.TryGetCurrentPattern(ValuePattern.Pattern,out pattern)) {
                        target=element;kind=((ValuePattern)pattern).Current.IsReadOnly?"GetText":"Text";
                    } else if(element.TryGetCurrentPattern(InvokePattern.Pattern,out pattern) ||
                              element.TryGetCurrentPattern(TogglePattern.Pattern,out pattern) ||
                              element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern)) {
                        target=element;kind="Click";
                    } else if(target==null && (!string.IsNullOrEmpty(info.AutomationId) || !string.IsNullOrEmpty(info.Name))) {
                        target=element;kind="GetText";
                    }
                }
                element=walker.GetParent(element);
            }
            if(top==null || string.IsNullOrWhiteSpace(top.Current.Name)) return null;
            if(request=="Record") {
                if(top.Current.ProcessId==Process.GetCurrentProcess().Id || top.Current.BoundingRectangle.IsEmpty) return null;
                return new Match{Window=top,Title=top.Current.Name,Rect=top.Current.BoundingRectangle};
            }
            if(target==null || target.Equals(top)) return null;
            var data=target.Current;
            bool useId=!string.IsNullOrEmpty(data.AutomationId);
            string id=useId?data.AutomationId:data.Name;
            if(string.IsNullOrWhiteSpace(id) || data.BoundingRectangle.IsEmpty) return null;
            var step=new Step(request??kind,Step.AsText(top.Current.Name),useId?"Id":"Name",Step.AsText(id));
            if(step.Kind=="Select") step.Values[3]=Step.AsText(item);
            return new Match{Rect=data.BoundingRectangle,Step=step,Window=top,Title=top.Current.Name};
        }
        void StartCapture(bool continuous) {
            if(continuous) Pick(null,"Record");
            else Pick(delegate(Step selected) {if(selected!=null) Edit(selected,steps.Count,false);});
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
        void Pick(Action<Step> callback,string kind=null) {
            onPick=callback; wanted=kind;
            if (!Apply()) return;
            host=(HwndSource)PresentationSource.FromVisual(ui);
            if (!RegisterHotKey(host.Handle,110,0x4000,0x77) || !RegisterHotKey(host.Handle,111,0x4000,0x1B)) {
                UnregisterHotKey(host.Handle,110); Error("F8 or Escape is in use by another app."); return;
            }
            host.AddHook(HotKey);
            picking=true; pickSession++; current=null;hoverMatch=null;
            Refresh();
            outline=Overlay(new Border {BorderBrush=Color("#6944FF"), BorderThickness=new Thickness(3), Background=Color("#186944FF")});
            description=Label("Point at a field, button or table",13,"#C6D9FF");
            var panel=new StackPanel();
            panel.Children.Add(Label(wanted=="Record"?"F8 records this window including text  ·  Esc cancels":"ShellFlow    /    F8 to select    ·    Esc to cancel",14,"White",true));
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
            try { match=await Task.Run(delegate { return Inspect(AutomationElement.FromPoint(new Point(p.X,p.Y)),wanted); }); }
            catch(Exception) { /* controls may disappear during inspection */ }
            finally { inspecting=false; }
            if (!picking || session!=pickSession) return;
            hoverMatch=match;
            current=match==null?null:match.Step;
            hoverBounds=match==null ? Rect.Empty : match.Rect;
            if (match==null) {
                outline.Hide(); description.Text=wanted=="Record"?"Point at another app window":"Point at a supported field, button or table"; return;
            }
            description.Text=wanted=="Record"?match.Title:current.Label+"    /    "+current.Values[2]+"    /    "+current.Values[0];
            var rect=match.Rect;
            outline.Show();
            SetWindowPos(new WindowInteropHelper(outline).Handle,new IntPtr(-1),(int)rect.X,(int)rect.Y,(int)rect.Width,(int)rect.Height,0x10);
        }
        IntPtr HotKey(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
            if (msg==0x0312 && picking && (wp.ToInt32()==110 || wp.ToInt32()==111)) {
                handled=true;
                Pixel point; GetCursorPos(out point);
                if (wp.ToInt32()==110 && (hoverMatch==null || !hoverBounds.Contains(new Point(point.X,point.Y)))) {
                    description.Text="Wait for the outline or try another control."; return IntPtr.Zero;
                }
                var chosen=wp.ToInt32()==110 ? current : null;
                var callback=onPick;
                var selected=hoverMatch;
                EndPick();
                if(wanted=="Record") {
                    if(wp.ToInt32()==110) BeginRecording(selected);
                    return IntPtr.Zero;
                }
                ui.Dispatcher.BeginInvoke(new Action(delegate {
                    if (ui.WindowState==WindowState.Minimized) ui.WindowState=WindowState.Normal;
                    ui.Activate();
                    callback(chosen);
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
