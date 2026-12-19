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

namespace ShellFlow {
    partial class Studio {
        static void Check(bool ok,string reason) { if(!ok) throw new Exception(reason); }
        void CheckUpgrade(string dir) {
            Check(ui.Title==Workflow.Title && typeof(Studio).Assembly.GetName().Name==Workflow.Product,"Studio branding");
            string original="Write-Output '"+Workflow.LegacyProduct+"'\n"+new Step("WebClose").Source;
            string previous=Workflow.Wrap(original).Replace(Workflow.Product,Workflow.LegacyProduct);
            Check(Workflow.Unwrap(previous)==original,"Preserve user text while importing older browser scripts");
            string root=ModuleCatalog.DataRoot;
            try {
                ModuleCatalog.DataRoot=Path.GetFullPath(Path.Combine(dir,"upgrade-"+Guid.NewGuid().ToString("N")));
                string folder=Path.Combine(ModuleCatalog.DataRoot,Workflow.LegacyProduct);
                Directory.CreateDirectory(folder);
                string oldCatalog=Path.Combine(folder,"catalog.txt");
                File.WriteAllText(oldCatalog,"# SampleModule\n");
                Check(ModuleCatalog.Selection.Single()=="SampleModule" &&
                    File.Exists(Path.Combine(ModuleCatalog.DataRoot,Workflow.Product,"catalog.txt")),"Import earlier module selections");
                ModuleCatalog.Save(new string[0],"");
                Check(ModuleCatalog.Selection.Length==0 && File.ReadAllText(oldCatalog)=="# SampleModule\n","Respect new catalog and preserve earlier selections");
            } finally {ModuleCatalog.DataRoot=root;}
        }
        void Capture(string path) {
            ui.UpdateLayout();
            var surface=(FrameworkElement)ui.Content;
            var bitmap=new RenderTargetBitmap((int)surface.ActualWidth,(int)surface.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(surface);
            var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create(path)) png.Save(stream);
        }
        DispatcherOperation AcceptDialog() {
            return ui.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
                var window=ui.OwnedWindows.Cast<Window>().Single();
                var bar=(StackPanel)((DockPanel)window.Content).Children[0];
                ((Button)bar.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
        }
        void Test(string dir) {
            ui.ContentRendered+=async delegate {
                int result=1;
                Action<string> log=s=>File.AppendAllText(Path.Combine(dir,"run.txt"),s+Environment.NewLine);
                try {

                    await Task.Delay(200);
                    CheckUpgrade(dir);
                    log("ShellFlow identity, earlier workflow import and module catalog upgrade passed");
                    foreach(var a in Library.All) {
                        var step=new Step(a.Kind);
                        for(int i=0;i<step.Values.Length;i++) if(step.Values[i]=="") step.Values[i]="Sample";
                        step.Validate();
                        var test=Workflow.Parse(step.Source);
                        Check(test.Steps.Count==1 && test.Steps[0].Kind==step.Kind && test.Compose()==step.Source,
                            "Round trip "+step.Kind+" became "+test.Steps.First().Kind+"  "+step.Source);
                        string wrapped=Workflow.Wrap(step.Source);
                        Check(Workflow.Unwrap(wrapped)==step.Source && !wrapped.Contains(Workflow.LegacyProduct),"Helper embedding "+step.Kind);
                        string previous=wrapped.Replace(Workflow.Product,Workflow.LegacyProduct);
                        Check(Workflow.Unwrap(previous)==step.Source.Replace(Workflow.Product,Workflow.LegacyProduct),"Earlier activity import "+step.Kind);
                    }
                    log("Parsed and round-tripped "+Library.All.Count+" activities");
                    foreach(var a in Library.Cmdlets) {
                        var step=Step.Recognize(a.Label);
                        Check(step.Source==a.Label && step.Kind==a.Kind,"Cmdlet "+a.Label);
                    }
                    SetLibrary(true);
                    Check(Txt("Total").Text==Library.Cmdlets.Count.ToString(),"Command tab");
                    Get<TextBox>("Search").Text="Get-Date";
                    Check(Txt("Total").Text=="1","Command filter");
                    Get<TextBox>("Search").Text="archive DestinationPath";
                    Check(Get<Panel>("Palette").Children.Count>=2 && Txt("Total").Text!="0","Search by module and parameter");
                    Get<TextBox>("Search").Clear();
                    Get<ComboBox>("Category").SelectedItem="Archive";
                    Check(Txt("Total").Text=="2","Module grouping");
                    SetLibrary(false);
                    Load("$stamp = Get-Date -Format 'yyyy'\nWrite-Output -InputObject $stamp",null,"Clock.ps1");
                    Check(steps[0].Kind=="Get-Date","Recognize named command arguments");
                    var accepted=AcceptDialog();Edit(steps[0].Copy(),0,true);await accepted;
                    Check(await Run(new Arguments()) && output.Text.Trim()==DateTime.Now.ToString("yyyy"),"Cmdlet form: "+output.Text);
                    log("Command library: "+Library.Cmdlets.Count+" commands, named parameters and execution passed");
                    Load(Workflow.Sample,null,"Names.ps1");
                    accepted=AcceptDialog();EditInputs();await accepted;
                    Check(Body==Workflow.Sample,"Input form changed defaults");
                    accepted=AcceptDialog();var defaults=Ask(false);await accepted;
                    Check(defaults!=null && defaults.Values.Count==0,"Run dialog defaults");
                    Check(document.Inputs.Count()==2 && steps.Count==4,"Parameter or card count");
                    Move(1,3);Check(steps[1].Kind=="Unique","Reorder");
                    Undo(false);Check(Body==Workflow.Sample,"Undo");
                    Undo(true);Check(steps[1].Kind=="Unique","Redo");Undo(false);
                    var closing=ui.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
                        ui.OwnedWindows.Cast<Window>().Single().Close();
                    }));
                    Edit(steps[0].Copy(),0,true);await closing;
                    Check(Body==Workflow.Sample,"Edit cancelled");
                    Check(await Run(new Arguments()),"Example: "+output.Text);
                    Check(output.Text.Trim().Replace("\r","")=="Alex\nJo\nSam","Names: "+output.Text);
                    Capture(Path.Combine(dir,"studio.png"));
                    var input=new Arguments();input.Values["Names"]="Zoë|Tim|Tim";input.Values["Separator"]="|";
                    Check(await Run(input) && output.Text.Contains("Zoë") && !output.Text.Contains("Alex"),"Input overrides: "+output.Text);
                    Load("param([int]$N, [switch]$Flag, [string[]]$Names)\n$items = @($input)\n$N + 4\n$Flag.IsPresent\n$Names[1]\n$items.Count",null,"Pipeline.ps1");
                    var data=new Arguments{Lines=new[]{"a","b","c"}};
                    data.Values["N"]="7";data.Values["Flag"]=true;data.Values["Names"]=new[]{"one","two"};
                    Check(await Run(data) && output.Text.Trim().Replace("\r","")=="11\nTrue\ntwo\n3","Pipeline: "+output.Text);
                    log("Editor, input parameters, array, switch, Unicode and pipeline passed");
                    var text=new Step("Set","value",Step.AsText("$name 'quoted' $(1+2)"));
                    Check(Workflow.Parse(text.Source).Steps.Single().Values[1]==text.Values[1],"Literal escaping");
                    var temp=Path.GetFullPath(Path.Combine(dir,"data.csv"));
                    var tasks=new[]{new Step("Json","rows","[{\"Amount\":3},{\"Amount\":5}]"),
                        new Step("SaveCsv","$rows",temp),new Step("Csv","imported",temp),
                        new Step("Sum","total","$imported","Amount"),new Step("Out","$total")};
                    Load(string.Join("\n",tasks.Select(x=>x.Source)),null,"Data.ps1");
                    Check(await Run(new Arguments()) && output.Text.Trim()=="8","CSV and JSON: "+output.Text);
                    log("JSON, CSV file write/read and sum passed");
                    string book=Path.GetFullPath(Path.Combine(dir,Guid.NewGuid().ToString("N")+".xlsx"));
                    var report=new[]{
                        new Step("Csv","imported",temp),
                        new Step("SheetSave",book,"Sales & Ops","$imported"),
                        new Step("WaitFile",book,"1"),
                        new Step("Sheets","sheets",book),
                        new Step("Out","$sheets"),
                        new Step("SheetRows","rows",book,"Sales & Ops"),
                        new Step("Average","average","$rows","Amount"),
                        new Step("Out","$average"),
                        new Step("SheetCell","number",book,"Sales & Ops","A3"),
                        new Step("Out","$number")
                    };
                    string sheetCode="param([string]$Label = 'Report')\n\n"+string.Join("\n",report.Select(a=>a.Source));
                    var full=Workflow.Wrap(sheetCode);
                    Check(Workflow.Unwrap(full)==sheetCode && full.Contains("function Wait-FlowFile") && !full.Contains("UIAutomationClient"),"Selective helper modules");
                    File.WriteAllText(Path.Combine(dir,"report.ps1"),full,new System.Text.UTF8Encoding(true));
                    Load(Workflow.Unwrap(full),null,"Report.ps1");
                    Check(await Run(new Arguments()) && output.Text.Trim().Replace("\r","")=="Sales & Ops\n4\n5","Spreadsheet and file wait: "+output.Text);
                    log("Workbook export, sheet list, cell read, table import and average passed");
                    Load("$items = @('a','b')\n$items += ,'c'\n$reverse = @(& { $copy = @($items); [array]::Reverse($copy); $copy })\n$lookup = [ordered]@{}\n$lookup['a'] = '5'\n$lookup['a']\n$reverse -join ','",null,"Lists.ps1");
                    Check(await Run(new Arguments()) && output.Text.Trim().Replace("\r","")=="5\nc,b,a","Lists: "+output.Text);
                    log("List and dictionary actions passed");
                    await TestDialog(log);
                    Load(new Step("Repeat").Source,null,"Loop.ps1");
                    InsertIn(lanes[1],0,new Step("Out","$i"));
                    InsertIn(lanes[1],1,new Step("Out","ok"));
                    Check(await Run(new Arguments()) && output.Text.Trim().Replace("\r","")=="1\nok\n2\nok\n3\nok","Nested: "+output.Text);
                    log("Nested loop passed");
                    Load("foreach ($item in 1..3) {\n    if ($item -eq 1) {\n        Write-Output -InputObject 'first'\n    } else {\n        Write-Output -InputObject 'later'\n    }\n}",null,"Branches.ps1");
                    Check(lanes.Count==4 && lanes[2].Panel.Children.Count==1 && lanes[3].Panel.Children.Count==1,"Nested visual branches");
                    InsertIn(lanes[2],1,new Step("Out","$item"));
                    MoveCard(lanes[2],1,lanes[3],1);
                    Check(lanes[2].Items.Count==1 && lanes[3].Items.Count==2 && Txt("Count").Text=="5","Move between branches");
                    string nested=Workflow.Unwrap(Workflow.Wrap(Body));
                    Load(nested,null,"Branches.ps1");
                    Check(lanes.Count==4 && lanes[3].Panel.Children.Count==2,"Nested reopen");
                    Check(await Run(new Arguments()) && output.Text.Trim().Replace("\r","")=="first\nlater\n2\nlater\n3","Branch results: "+output.Text);
                    Capture(Path.Combine(dir,"branches.png"));
                    log("Nested visual blocks, moving between branches and reopening passed");
                    await TestIntegrations(dir,log);
                    string title=Environment.GetEnvironmentVariable("SHELLFLOW_TEST_TARGET");
                    if(!string.IsNullOrEmpty(title)) {
                        var targets=await Task.Run(delegate {
                            var w=AutomationElement.RootElement.FindFirst(TreeScope.Children,new PropertyCondition(AutomationElement.NameProperty,title));
                            return new[]{"Field","Accept","Options","Records"}.Select(id=>{
                                var el=w.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
                                return Inspect(el);
                            }).ToArray();
                        });
                        Check(targets.All(m=>m!=null && m.Step.Values[0]==title),"External picker");
                        log("Picker: "+string.Join(",",targets.Select(m=>m.Step.Kind)));
                        Check(string.Join(",",targets.Select(m=>m.Step.Kind))=="Text,Click,Select,Table","Wrong picker type");
                        await TestRecording(title,log);
                        var actions=new[]{
                            new Step("WaitUi",title,"Id","Field","2"),new Step("Text",title,"Id","Field","$Message"),
                            new Step("Click",title,"Id","Accept"),new Step("GetText",title,"Id","Field","text"),
                            new Step("Out","$text"),new Step("Select",title,"Id","Options","Green"),
                            new Step("Selection",title,"Id","Options","choice"),new Step("Out","$choice"),
                            new Step("Check",title,"Id","Enabled"),new Step("Checked",title,"Id","Enabled","checked"),
                            new Step("Out","$checked"),new Step("Uncheck",title,"Id","Enabled"),new Step("Items",title,"Id","Options","list"),
                            new Step("Out","$list"),new Step("Select",title,"Id","Cities","Toronto"),
                            new Step("Selection",title,"Id","Cities","city"),new Step("Out","$city"),
                            new Step("Exists",title,"Id","Missing","exists"),new Step("Out","$exists"),
                            new Step("WaitGone",title,"Id","Missing","1"),new Step("Info",title,"Id","Field","details"),
                            new Step("Table",title,"Id","Records","rows"), new Step("Script","$rows[0].Process"),
                            new Step("WindowWait",title,"1"),new Step("WindowExists","present",title),new Step("Out","$present"),
                            new Step("ClearUi",title,"Id","Field"),new Step("AppendUi",title,"Id","Field","Check"),
                            new Step("TextWait",title,"Id","Field","Check","1"),new Step("IndexUi",title,"Id","Options","0"),
                            new Step("Selection",title,"Id","Options","choice"),new Step("Out","$choice")
                        };
                        string source="param([string]$Message)\n\n"+string.Join("\n",actions.Select(a=>a.Source));
                        string filePath=Path.GetFullPath(Path.Combine(dir,"Desktop.ps1"));
                        File.WriteAllText(filePath,Workflow.Wrap(source),new System.Text.UTF8Encoding(true));
                        Load(Workflow.Unwrap(File.ReadAllText(filePath)),filePath,"Desktop.ps1");
                        Check(Body==source,"Saved desktop file differs");
                        accepted=AcceptDialog();Edit(steps[1].Copy(),1,true);await accepted;
                        Check(Body==source,"Target form changed a field");
                        var args=new Arguments();args.Values["Message"]="External test";
                        bool ok=await Run(args);log(output.Text);
                        Check(ok && output.Text.Trim().Replace("\r","")=="External test\nGreen\nTrue\nRed\nGreen\nToronto\nFalse\npowershell\nTrue\nRed","Desktop results");
                    }
                    result=0; log("PASS");
                } catch(Exception ex) { File.WriteAllText(Path.Combine(dir,"failure.txt"),ex.ToString()); }
                Application.Current.Shutdown(result);
            };
        }

        async Task TestDialog(Action<string> log) {
            string title="ShellFlow confirmation "+Guid.NewGuid().ToString("N");
            Load(new Step("YesNo","answer",title,"Temporary dialog test").Source+"\nWrite-Output -InputObject $answer",null,"Dialog.ps1");
            var execution=Run(new Arguments());
            bool clicked=false;
            int pid=child.Id;
            for(int i=0;i<50 && !execution.IsCompleted;i++) {
                await Task.Delay(100);
                if(clicked) continue;
                clicked=await Task.Run(delegate {
                    var target=Target(title);
                    if(target==null || target.Current.ProcessId!=pid) return false;
                    var yes=Child(target,"6");
                    if(yes==null) return false;
                    ((InvokePattern)yes.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    return true;
                });
            }
            if(!execution.IsCompleted) RunOrStop();
            Check(await execution && clicked && output.Text.Trim()=="True","Confirmation dialog: "+output.Text);
            log("Confirmation dialog input passed");
        }
        static AutomationElement Target(string title) {
            return AutomationElement.RootElement.FindFirst(TreeScope.Children,
                new PropertyCondition(AutomationElement.NameProperty,title));
        }
        static AutomationElement Child(AutomationElement parent,string id) {
            return parent.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
        }
        async Task TestRecording(string title,Action<string> log) {
            Load("",null,"Recording.ps1");
            host=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(ui);
            var match=await Task.Run(()=>Inspect(Child(Target(title),"Field"),"Record"));
            Check(match!=null && match.Title==title,"Record window selection");
            BeginRecording(match);
            for(int i=0;i<100 && toolbar==null;i++) await Task.Delay(50);
            Check(toolbar!=null,"Recorder failed to start");
            await Task.Run(delegate {
                var target=Target(title);
                var edit=(ValuePattern)Child(target,"Field").GetCurrentPattern(ValuePattern.Pattern);
                edit.SetValue("D");System.Threading.Thread.Sleep(90);
                edit.SetValue("Demo");System.Threading.Thread.Sleep(180);
                ((InvokePattern)Child(target,"Accept").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                System.Threading.Thread.Sleep(180);
                var list=Child(target,"Options");
                var item=list.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"Green"));
                ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                System.Threading.Thread.Sleep(180);
                ((TogglePattern)Child(target,"Enabled").GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            });
            await Task.Delay(450);
            log("Recorded: "+string.Join(" | ",captured.Select(s=>s.Source))+" / ignored "+recorder.Ignored);
            Check(string.Join(",",captured.Select(s=>s.Kind))=="Text,Click,Select,Check" && captured[0].Values[3]=="Demo","Continuous recorder");
            recorder.Paused=true;
            await Task.Run(delegate {
                var target=Target(title);
                ((ValuePattern)Child(target,"Field").GetCurrentPattern(ValuePattern.Pattern)).SetValue("Reset");
                ((TogglePattern)Child(target,"Enabled").GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            });
            await Task.Delay(200);Check(captured.Count==4,"Pause recording");
            var review=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            review.Tick+=delegate {
                if(!ui.OwnedWindows.Cast<Window>().Any(w=>w.Title=="Review recording")) return;
                review.Stop();AcceptDialog();
            };
            review.Start();FinishRecording();
            for(int i=0;i<120 && steps.Count==0;i++) await Task.Delay(50);
            review.Stop();
            Check(steps.Count==4 && !recording && Body.Contains("Select-UiItem"),"Review recording");
            Check(await Run(new Arguments()),"Recorded workflow replay: "+output.Text);
            string applied=await Task.Run(()=>Child(Target(title),"Result").Current.Name);
            Check(applied=="Demo","Recorded action replay value: "+applied);
            Undo(false);Check(steps.Count==0,"Recording should undo as a batch");
            log("Recording review, pause, replay, and batch undo passed");
        }
    }
}
