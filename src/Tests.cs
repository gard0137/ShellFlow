using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;

namespace FlowShell {
    partial class Studio {
        static void Check(bool ok,string reason) { if(!ok) throw new Exception(reason); }
        void Capture(string path) {
            ui.UpdateLayout();
            var surface=(FrameworkElement)ui.Content;
            var bitmap=new RenderTargetBitmap((int)surface.ActualWidth,(int)surface.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(surface);
            var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create(path)) png.Save(stream);
        }
        void Test(string dir) {
            ui.ContentRendered+=async delegate {
                int result=1;
                Action<string> log=s=>File.AppendAllText(Path.Combine(dir,"run.txt"),s+Environment.NewLine);
                try {
                    await Task.Delay(350);
                    Capture(Path.Combine(dir,"studio.png"));
                    log("Cards: "+string.Join(",",steps.Select(s=>s.Kind)));
                    var original=Body;
                    // Reset any previous failure report before this run.
                    File.WriteAllText(Path.Combine(dir,"failure.txt"),"");
                    bool sawEditor=false;
                    var closing=ui.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
                        var popup=ui.OwnedWindows.Cast<Window>().SingleOrDefault();
                        if (popup==null) return;
                        sawEditor=popup.Title=="Edit Set text";
                        popup.Close();
                    }));
                    Edit(steps[0].Copy(),0,true);
                    await closing;
                    Check(sawEditor && Body==original,"Open and cancel action editor");
                    var handle=new System.Windows.Interop.WindowInteropHelper(ui).Handle;
                    Pick(); Check(picking && banner.IsVisible,"Picker and keyboard shortcuts");
                    EndPick();
                    var picked=await Task.Run(delegate {
                        var window=AutomationElement.FromHandle(handle);
                        var table=window.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,Workflow.Table));
                        var cells=(GridPattern)table.GetCurrentPattern(GridPattern.Pattern);
                        return Inspect(cells.GetItem(0,1));
                    });
                    log("Grid picker: "+ (picked==null ? "none":picked.Step.Source));
                    Check(picked!=null && picked.Step.Kind=="Table" && picked.Step.Target==Workflow.Table,"Grid picker");
                    var script=Workflow.Wrap(original);
                    File.WriteAllText(Path.Combine(dir,"Pending orders.ps1"),script,new System.Text.UTF8Encoding(true));
                    var savedPath=Path.GetFullPath(Path.Combine(dir,"Pending orders.ps1"));
                    Load(Workflow.Unwrap(File.ReadAllText(savedPath)),savedPath,"Pending orders.ps1");
                    Check(Body==original,"Save round trip");
                    var info=new System.Diagnostics.ProcessStartInfo {
                        FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe"),
                        Arguments="-NoProfile -NonInteractive -File \""+savedPath+"\"",
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
                    };
                    info.EnvironmentVariables["FLOWSHELL_STUDIO_PID"]=System.Diagnostics.Process.GetCurrentProcess().Id.ToString();
                    using(var session=System.Diagnostics.Process.Start(info)) {
                        var standard=session.StandardOutput.ReadToEndAsync();
                        var error=session.StandardError.ReadToEndAsync();
                        await Task.Run(delegate{session.WaitForExit();});
                        var resultText=await standard;
                        Check(session.ExitCode==0 && resultText.Contains("SO-1046") && grid.Items.Count==3,"Standalone script: "+(await error));
                        log("Saved .ps1 executed via powershell.exe -File");
                    }
                    ResetOrders();
                    Check(string.Join(",",steps.Select(s=>s.Kind))=="Text,Click,Table,Code","Parsed card types");
                    var text=new Step("Text",Workflow.Search,"O'Brien $name $(1+2) #1;");
                    Check(Workflow.Parse(text.Source).Single().Value==text.Value,"Literal quoting");
                    Move(1,3); Check(steps[2].Kind=="Click","Reorder");
                    Undo(); Check(Body==original,"Undo");
                    RunOrStop();
                    for(int i=0; running && i<150; i++) await Task.Delay(100);
                    if (running) { RunOrStop(); throw new Exception("Timeout"); }
                    log("Sample: "+output.Text);
                    Capture(Path.Combine(dir,"output.png"));
                    Check(grid.Items.Count==3 && output.Text.Contains("Northline Supply") && output.Text.Contains("SO-1046") &&
                        output.Text.Contains("$720.00") && !output.Text.Contains("Shipped"),"Filtering and data extraction");
                    LoadFile("new"); ToggleRecording(); filter.Text="P"; filter.Text="Paid"; Filter();
                    grid.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
                        System.Windows.Input.MouseButton.Left){ RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent });
                    ToggleRecording();
                    log("Recorded: "+Body);
                    Check(steps.Count==4 && steps[0].Value=="Paid","Recording");
                    ResetOrders();
                    code.Text+="\r\n'Count: ' + $rows.Count";
                    Check(Apply(),"Custom code");
                    RunOrStop();
                    for(int i=0;running && i<150;i++) await Task.Delay(100);
                    log("Replay: "+output.Text);
                    Check(output.Text.Contains("Count: 2") && output.Text.Contains("Riverbend Ltd."),"Replay");

                    string external=Environment.GetEnvironmentVariable("FLOWSHELL_TEST_TARGET");
                    if (!string.IsNullOrEmpty(external)) {
                        var targets=await Task.Run(delegate {
                            var window=AutomationElement.RootElement.FindFirst(TreeScope.Children,
                                new PropertyCondition(AutomationElement.NameProperty,external));
                            return new[]{"Field","Accept"}.Select(id=>{
                                var r=window.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id)).Current.BoundingRectangle;
                                var hit=AutomationElement.FromPoint(new Point(r.X+r.Width/2,r.Y+r.Height/2));
                                if(hit.Current.ProcessId!=window.Current.ProcessId) throw new Exception("The test window is covered.");
                                return Inspect(hit);
                            }).ToArray();
                        });
                        Check(targets.All(m=>m!=null && m.Step.Window==external) && targets[0].Step.Kind=="Text" && targets[1].Step.Kind=="Click","External picker");
                        targets[0].Step.Value="External test";
                        var externalCode=Workflow.Body(targets.Select(m=>m.Step));
                        log("External actions: "+externalCode);
                        Load(externalCode,null,"External.ps1");
                        RunOrStop();
                        for (int i=0;running && i<100;i++) await Task.Delay(100);
                        log(output.Text);
                        Check(output.Text.Contains("Completed without"),"External run");
                    }
                    result=0; log("PASS");
                } catch(Exception ex) { File.WriteAllText(Path.Combine(dir,"failure.txt"),ex.ToString()); }
                Application.Current.Shutdown(result);
            };
        }
    }
}
