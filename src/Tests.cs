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
                    foreach(var a in Library.All) {
                        var step=new Step(a.Kind);
                        for(int i=0;i<step.Values.Length;i++) if(step.Values[i]=="") step.Values[i]="Sample";
                        step.Validate();
                        var test=Workflow.Parse(step.Source);
                        Check(test.Steps.Count==1 && test.Steps[0].Kind==step.Kind && test.Compose()==step.Source,
                            "Round trip "+step.Kind+" became "+test.Steps.First().Kind+"  "+step.Source);
                        Check(Workflow.Unwrap(Workflow.Wrap(step.Source))==step.Source,"Helper embedding "+step.Kind);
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
                    Load(new Step("Repeat").Source,null,"Loop.ps1");
                    InsertNested(new Branch{Position=0,Field=2},new Step("Out","$i"),-1);
                    InsertNested(new Branch{Position=0,Field=2},new Step("Out","ok"),-1);
                    Check(await Run(new Arguments()) && output.Text.Trim().Replace("\r","")=="1\nok\n2\nok\n3\nok","Nested: "+output.Text);
                    log("Nested loop passed");
                    string title=Environment.GetEnvironmentVariable("FLOWSHELL_TEST_TARGET");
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
                            new Step("Table",title,"Id","Records","rows"), new Step("Script","$rows[0].Process")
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
                        Check(ok && output.Text.Trim().Replace("\r","")=="External test\nGreen\nTrue\nRed\nGreen\nToronto\nFalse\npowershell","Desktop results");
                    }
                    result=0; log("PASS");
                } catch(Exception ex) { File.WriteAllText(Path.Combine(dir,"failure.txt"),ex.ToString()); }
                Application.Current.Shutdown(result);
            };
        }
    }
}
