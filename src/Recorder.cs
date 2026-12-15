using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;

namespace FlowShell {
    // All subscriptions are rooted at one explicitly selected window. The UIA
    // apartment owns registration and teardown and processes events in order.
    sealed class CaptureSession {
        readonly AutomationElement root;
        readonly Action<Step> emit;
        readonly BlockingCollection<Action> pending=new BlockingCollection<Action>();
        readonly TaskCompletionSource<bool> ready=new TaskCompletionSource<bool>();
        readonly TaskCompletionSource<bool> finished=new TaskCompletionSource<bool>();
        readonly List<Action> cleanup=new List<Action>();
        public volatile bool Paused;
        public volatile bool IncludeText=true;
        public string Title {get;private set;}
        public int Ignored {get;private set;}
        public CaptureSession(AutomationElement window,string title,Action<Step> receive) {
            root=window; Title=title; emit=receive;
        }
        public Task Start() {
            var thread=new Thread(Listen){IsBackground=true,Name="FlowShell UI Automation"};
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();return ready.Task;
        }
        public Task Stop() {pending.CompleteAdding();return finished.Task;}
        void Queue(Action action) {
            if(Paused || pending.IsAddingCompleted) return;
            try {pending.Add(action);} catch(InvalidOperationException) { /* stopping */ }
        }
        void Listen() {
            try {
                AutomationPropertyChangedEventHandler changed=OnChanged;
                Automation.AddAutomationPropertyChangedEventHandler(root,TreeScope.Descendants,changed,
                    ValuePattern.ValueProperty,TogglePattern.ToggleStateProperty);
                cleanup.Add(()=>Automation.RemoveAutomationPropertyChangedEventHandler(root,changed));
                AutomationEventHandler triggered=OnAction;
                foreach(var id in new[]{InvokePattern.InvokedEvent,SelectionItemPattern.ElementSelectedEvent,SelectionItemPattern.ElementAddedToSelectionEvent}) {
                    Automation.AddAutomationEventHandler(id,root,TreeScope.Descendants,triggered);
                    cleanup.Add(()=>Automation.RemoveAutomationEventHandler(id,root,triggered));
                }
                ready.TrySetResult(true);
                foreach(var action in pending.GetConsumingEnumerable()) {
                    try {action();} catch(Exception) {Ignored++;} // e.g. transient popup has disappeared
                }
            } catch(Exception ex) { ready.TrySetException(ex); }
            finally {
                foreach(var unregister in cleanup) try {unregister();} catch(Exception) {}
                finished.TrySetResult(true);
            }
        }
        void OnChanged(object sender,AutomationPropertyChangedEventArgs e) {
            if(e.Property==ValuePattern.ValueProperty && !IncludeText) return;
            Queue(delegate {
                var el=(AutomationElement)sender;
                var info=el.Current;
                if(info.IsPassword) return;
                if(e.Property==ValuePattern.ValueProperty) {
                    if(!IncludeText || info.ControlType!=ControlType.Edit) return;
                    object value;
                    if(!el.TryGetCurrentPattern(ValuePattern.Pattern,out value) || ((ValuePattern)value).Current.IsReadOnly) return;
                    Publish(el,"Text",e.NewValue as string ?? ((ValuePattern)value).Current.Value);
                } else if(e.Property==TogglePattern.ToggleStateProperty) {
                    var state=e.NewValue is int ? (ToggleState)(int)e.NewValue :
                        e.NewValue is ToggleState ? (ToggleState)e.NewValue :
                        ((TogglePattern)el.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState;
                    if(state!=ToggleState.Indeterminate) Publish(el,state==ToggleState.On?"Check":"Uncheck");
                }
            });
        }
        void OnAction(object sender,AutomationEventArgs e) {
            Queue(delegate {
                var el=(AutomationElement)sender;
                var info=el.Current;
                if(info.IsPassword) return;
                if(e.EventId==InvokePattern.InvokedEvent) {
                    if(info.ControlType==ControlType.Edit || info.ControlType==ControlType.ComboBox ||
                       info.ControlType==ControlType.ListItem || info.ControlType==ControlType.DataItem ||
                       info.ControlType==ControlType.TabItem || info.ControlType==ControlType.CheckBox) return;
                    Publish(el,"Click");return;
                }
                if(info.ControlType==ControlType.RadioButton || info.ControlType==ControlType.TreeItem) {
                    Publish(el,"Click");return;
                }
                if(info.ControlType!=ControlType.ListItem && info.ControlType!=ControlType.TabItem) return;
                var parent=TreeWalker.ControlViewWalker.GetParent(el);
                for(int i=0;i<8 && parent!=null && !parent.Equals(root);i++) {
                    var type=parent.Current.ControlType;
                    if(type==ControlType.List || type==ControlType.ComboBox || type==ControlType.Tab) {
                        Publish(parent,"Select",info.Name);return;
                    }
                    parent=TreeWalker.ControlViewWalker.GetParent(parent);
                }
            });
        }
        void Publish(AutomationElement el,string kind,string value=null) {
            var info=el.Current;
            string title=root.Current.Name;
            if(info.IsPassword || info.ProcessId!=root.Current.ProcessId) return;
            bool useId=!string.IsNullOrWhiteSpace(info.AutomationId);
            var target=useId?info.AutomationId:info.Name;
            if(string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(target)) {Ignored++;return;}
            var step=new Step(kind,Step.AsText(title),useId?"Id":"Name",Step.AsText(target));
            if(value!=null) step.Values[3]=Step.AsText(value);
            emit(step);
        }
        public void InspectAt(Point point) {
            Queue(delegate {
                var el=AutomationElement.FromPoint(point);
                if(el==null || el.Current.ProcessId!=root.Current.ProcessId) return;
                var match=Studio.Inspect(el);
                if(match==null || match.Window==null || !match.Window.Equals(root)) return;
                var step=match.Step;
                if(step.Kind=="Text") step=new Step("GetText",step.Values.Take(3).ToArray());
                if(step.Kind=="Table" || step.Kind=="GetText") emit(step);
            });
        }
        public static void Append(List<Step> steps,Step step) {
            var last=steps.LastOrDefault();
            if(last!=null && step.Kind==last.Kind && step.Values.Take(3).SequenceEqual(last.Values.Take(3))) {
                if(step.Kind=="Text") {steps[steps.Count-1]=step;return;}
                if((step.Kind=="Select" || step.Kind=="Check" || step.Kind=="Uncheck") && last.Source==step.Source) return;
            }
            steps.Add(step);
        }
    }

    partial class Studio {
        CaptureSession recorder;
        Window toolbar;
        TextBlock captureCount,captureDetail;
        List<Step> captured=new List<Step>();
        bool finishing;
        bool recording {get{return recorder!=null;}}
        async void BeginRecording(Match match) {
            if(match==null || recording) return;
            captured.Clear();
            var session=new CaptureSession(match.Window,match.Title,step=>ui.Dispatcher.BeginInvoke(new Action(delegate {
                if(!recording) return;
                CaptureSession.Append(captured,step);ShowCapture();
            })));
            recorder=session;Refresh();Status("Connecting to "+match.Title);
            try {
                await session.Start();
                if(!recording || finishing) return;
                host=(HwndSource)PresentationSource.FromVisual(ui);
                bool f8=RegisterHotKey(host.Handle,112,0x4000,0x77);
                bool f9=RegisterHotKey(host.Handle,113,0x4000,0x78);
                host.AddHook(RecordKey);
                var stack=new StackPanel{Margin=new Thickness(15,11,15,11)};
                captureCount=Label("",15,"#283755",true);
                captureDetail=Label("",13,"#5D6B86");captureDetail.Margin=new Thickness(0,5,0,9);
                stack.Children.Add(captureCount);stack.Children.Add(captureDetail);
                var controls=new DockPanel();
                var pause=new Button{Content="Pause",Margin=new Thickness(6,0,6,0)};
                var stop=new Button{Content=f9?"Stop  F9":"Stop",Style=(Style)ui.FindResource("Primary")};
                var include=new CheckBox{Content="Capture text",IsChecked=true,VerticalAlignment=VerticalAlignment.Center,
                    ToolTip="Record changes in ordinary editable fields. Password fields are excluded."};
                include.Click+=delegate {session.IncludeText=include.IsChecked==true;};
                pause.Click+=delegate {session.Paused=!session.Paused;pause.Content=session.Paused?"Resume":"Pause";ShowCapture();};
                stop.Click+=delegate {FinishRecording();};
                DockPanel.SetDock(stop,Dock.Right);DockPanel.SetDock(pause,Dock.Right);
                controls.Children.Add(stop);controls.Children.Add(pause);controls.Children.Add(include);stack.Children.Add(controls);
                if(f8) {
                    var hint=Label("F8 adds a table or text read under the pointer",12,"#657693");
                    hint.Margin=new Thickness(0,7,0,0);stack.Children.Add(hint);
                }
                toolbar=new Window{Title="FlowShell recorder",Width=380,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
                    ShowInTaskbar=false,ShowActivated=false,Topmost=true,WindowStartupLocation=WindowStartupLocation.Manual,
                    Left=SystemParameters.WorkArea.Right-395,Top=SystemParameters.WorkArea.Top+18,Content=stack,Resources=ui.Resources};
                toolbar.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                    if(recording) {e.Cancel=true;ui.Dispatcher.BeginInvoke(new Action(FinishRecording));}
                };
                toolbar.Show();ShowCapture();
                Status("Recording "+match.Title+". Use Stop to review the captured actions.");
            } catch(Exception ex) {FinishRecording();Error(ex.Message);}
        }
        void ShowCapture() {
            if(toolbar==null || recorder==null) return;
            captureCount.Text=(recorder.Paused?"Paused":"●  Recording")+"   ·   "+captured.Count+" actions   /   "+recorder.Title;
            captureCount.Foreground=Color(recorder.Paused?"#6554B7":"#B3304D");
            var last=captured.LastOrDefault();
            captureDetail.Text=last==null?"Interact with the selected window.":last.Label+"   ·   "+last.Values[2];
        }
        IntPtr RecordKey(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
            if(msg==0x0312 && recording && !finishing) {
                if(wp.ToInt32()==113) {handled=true;ui.Dispatcher.BeginInvoke(new Action(FinishRecording));}
                if(wp.ToInt32()==112) {
                    handled=true;Pixel p;GetCursorPos(out p);recorder.InspectAt(new Point(p.X,p.Y));
                }
            }
            return IntPtr.Zero;
        }
        async void FinishRecording() {
            if(!recording || finishing) return;
            finishing=true;
            var session=recorder;
            host.RemoveHook(RecordKey);
            UnregisterHotKey(host.Handle,112);UnregisterHotKey(host.Handle,113);
            await session.Stop();
            await ui.Dispatcher.InvokeAsync(delegate {},DispatcherPriority.Background);
            recorder=null;finishing=false;
            if(toolbar!=null) {toolbar.Close();toolbar=null;}
            if(ui.WindowState==WindowState.Minimized) ui.WindowState=WindowState.Normal;
            ui.Activate();Refresh();
            try {Review(session.Ignored);}
            finally {captured.Clear();}
        }
        void Review(int ignored) {
            if(captured.Count==0) {Status("No actions captured. Try Pick element if the app does not expose automation events.",true);return;}
            var form=new Form(this,"Review recording","Add to workflow",680);
            form.Note("Select the actions to append. Edit any text values before saving. Values are saved in plain text.");
            if(ignored>0) form.Note(ignored+" events had no usable target.");
            var checks=new List<CheckBox>();
            var values=new Dictionary<int,TextBox>();
            for(int i=0;i<captured.Count;i++) {
                var step=captured[i];
                var box=new CheckBox{IsChecked=true,ToolTip=step.Source,Margin=new Thickness(2,7,0,4),
                    Content=Label((i+1)+".   "+step.Label+"   ·   "+(step.Kind=="Text"?step.Values[2]:step.Detail),14,"#233953",true)};
                checks.Add(box);form.Fields.Children.Add(box);
                if(step.Kind=="Text") {
                    string raw=step.Values[3];
                    var input=Box(raw.StartsWith("$$")?raw.Substring(1):raw);
                    input.AcceptsReturn=true;input.MaxHeight=90;input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
                    values.Add(i,input);form.Fields.Children.Add(input);
                }
            }
            var selected=new List<Step>();
            form.Accept=delegate {
                selected.Clear();
                for(int i=0;i<captured.Count;i++) if(checks[i].IsChecked==true) {
                    var step=captured[i].Copy();
                    if(values.ContainsKey(i)) step.Values[3]=Step.AsText(Workflow.Normalize(values[i].Text));
                    step.Validate();selected.Add(step);
                }
                if(selected.Count==0) throw new Exception("Select an action or cancel to discard the recording.");
                return true;
            };
            if(!form.Show()) {Status("Recording discarded.");return;}
            Change(delegate {steps.AddRange(selected);});
            Get<ScrollViewer>("Scroll").ScrollToEnd();
            Status("Added "+selected.Count+" recorded actions. Undo removes the whole recording.");
        }
    }
}
