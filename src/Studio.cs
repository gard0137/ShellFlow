using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle(ShellFlow.Workflow.Title)]
[assembly: System.Reflection.AssemblyProduct(ShellFlow.Workflow.Product)]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.0.0")]

namespace ShellFlow {
    partial class Studio {
        Window ui;
        TextBox code, output;
        Workflow document;
        Stack<string> redo=new Stack<string>();
        List<Step> steps = new List<Step>();
        Stack<string> history = new Stack<string>();
        string savedBody = "", file, baseline = "";
        bool updating, running, testing;
        T Get<T>(string name) where T:class { return (T)ui.FindName(name); }
        Button Btn(string name) { return Get<Button>(name); }
        TextBlock Txt(string name) { return Get<TextBlock>(name); }
        static Brush Color(string s) { return (Brush)new BrushConverter().ConvertFromString(s); }
        void Status(string message, bool bad = false) {
            Txt("Status").Text = message;
            Txt("Status").ToolTip = message;
            Get<System.Windows.Shapes.Ellipse>("Light").Fill = Color(bad ? "#E2445C" : "#13A381");
        }
        void Error(string s) {
            Status(s, true);
            if (!testing) MessageBox.Show(ui, s, Workflow.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        [STAThread] static int Main(string[] args) {
            bool test = args.Length == 2 && args[0] == "--test";
            try {
                if(args.Length==1 && args[0]=="--build-example") {
                    var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\examples\SupplyReport");
                    string sample=Workflow.Wrap(File.ReadAllText(path+".steps.txt").TrimEnd());
                    if(!File.Exists(path+".ps1") || File.ReadAllText(path+".ps1")==sample.Replace(Workflow.Product,Workflow.LegacyProduct))
                        File.WriteAllText(path+".ps1",sample,new System.Text.UTF8Encoding(true));
                    return 0;
                }
                if(test) ModuleCatalog.DataRoot=Path.GetFullPath(Path.Combine(args[1],"modules-cache"));
                var app = new Application();
                var editor = new Studio(test);
                if (test) editor.Test(args[1]);
                else if(args.Length==1 && Path.GetExtension(args[0]).Equals(".ps1",StringComparison.OrdinalIgnoreCase)) {
                    string path=Path.GetFullPath(args[0]);
                    editor.Load(Workflow.Unwrap(File.ReadAllText(path)),path,Path.GetFileName(path));
                    editor.Status("Opened for editing. Review the script before running it.");
                }
                return app.Run(editor.ui);
            } catch(Exception ex) {
                if(args.Length==1 && args[0]=="--build-example") return 1;
                if (test) File.WriteAllText(Path.Combine(args[1], "failure.txt"), ex.ToString());
                else MessageBox.Show(ex.ToString(), Workflow.Title);
                return 1;
            }
        }
        Studio(bool test) {
            testing = test;
            ui = (Window)XamlReader.Parse(Workflow.Resource("Studio.xaml"));
            ui.MinHeight = Math.Min(ui.MinHeight,SystemParameters.WorkArea.Height);
            ui.MinWidth = Math.Min(ui.MinWidth,SystemParameters.WorkArea.Width);
            ui.MaxHeight = SystemParameters.WorkArea.Height;
            ui.MaxWidth = SystemParameters.WorkArea.Width;

            code=Get<TextBox>("Code"); output=Get<TextBox>("Output");
            InitCards();
            Btn("ManageModules").Click+=delegate {ManageModules();};
            Btn("New").Click+=delegate {LoadFile("new");};
            Btn("Sample").Click+=delegate {LoadFile("sample");};
            Btn("Open").Click+=delegate {LoadFile("open");};
            Btn("Save").Click+=delegate {Save();};
            Btn("Run").Click+=delegate {RunOrStop(Keyboard.Modifiers==ModifierKeys.Shift);};
            Btn("Undo").Click+=delegate {Undo(false);};
            Btn("Redo").Click+=delegate {Undo(true);};
            Btn("ApplyCode").Click+=delegate {Apply();};
            Btn("Pick").Click+=delegate {StartCapture(false);};
            Btn("Record").Click+=delegate {StartCapture(true);};
            Btn("Custom").Click+=delegate {Add("Script",steps.Count);};
            Btn("Arguments").Click+=delegate {EditInputs();};
            Txt("ParamInfo").MouseLeftButtonDown+=delegate {if(!running && !picking && !recording) EditInputs();};
            Btn("Clear").Click+=delegate {output.Clear();Txt("Result").Text="";};
            Btn("CopyOutput").Click+=delegate {CopyText(output.Text);};
            Btn("CopyCode").Click+=delegate {
                try {if(Apply()) CopyText(Workflow.Wrap(Body));}
                catch(Exception ex) {Error(ex.Message);}
            };
            code.TextChanged+=delegate {
                int lines=code.Text.Count(c=>c=='\n')+1;
                Txt("Numbers").Text=string.Join("\n",Enumerable.Range(1,lines));
                if(!updating) Refresh();
            };
            code.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate(object sender,ScrollChangedEventArgs e) {
                Get<ScrollViewer>("NumbersScroll").ScrollToVerticalOffset(e.VerticalOffset);
            }));
            ui.PreviewKeyDown+=delegate(object sender, KeyEventArgs e) {
                if(picking || recording) return;
                if(e.Key==Key.F5) RunOrStop(Keyboard.Modifiers==ModifierKeys.Shift);
                else if(running || Keyboard.Modifiers!=ModifierKeys.Control) return;
                else if(e.Key==Key.S) Save();
                else if(e.Key==Key.O) LoadFile("open");
                else if(e.Key==Key.N) LoadFile("new");
                else if(e.Key==Key.Enter) Apply();
                else if(e.Key==Key.I) EditInputs();
                else if(e.Key==Key.F) {Get<TextBox>("Search").Focus();Get<TextBox>("Search").SelectAll();}
                else if(e.Key==Key.Z && !code.IsKeyboardFocused) Undo(false);
                else if(e.Key==Key.Y && !code.IsKeyboardFocused) Undo(true);
                else return;
                e.Handled=true;
            };
            ui.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                if(testing) return;
                if(picking) {EndPick();e.Cancel=true;return;}
                if(recording) {FinishRecording();e.Cancel=true;return;}
                if(running) {Error("Stop the running workflow first.");e.Cancel=true;return;}
                e.Cancel=!Confirm();
            };
            Load("",null,"Untitled.ps1");
            Status("Ready   /   Choose Example for a runnable workflow, or drag an activity to get started.");
        }
        void CopyText(string text) {
            try {if(!string.IsNullOrEmpty(text)) {Clipboard.SetText(text);Status("Copied to clipboard.");}}
            catch(Exception ex) {Error(ex.Message);}
        }
        string display;
        string Body {get {return Workflow.Normalize(code.Text);}}
        void Load(string source,string path,string name) {
            var doc=Workflow.Parse(source);
            history.Clear();redo.Clear();file=path;display=name;savedBody=doc.Original;
            Render(doc);
            output.Text="Run with F5 to see output here.";output.Foreground=Color("#A4B5CC");
            Txt("Result").Text="";
        }
        void Render(Workflow doc) {
            document=doc;steps=doc.Steps;baseline=doc.Original;
            updating=true;
            if(Body!=baseline) code.Text=baseline.Replace("\n","\r\n");
            updating=false;
            var names=doc.Inputs.Select(p=>p.Name.Extent.Text).ToArray();
            Txt("ParamInfo").Text=names.Length==0?"＋  Define script inputs":string.Join("   ",names);
            Txt("ParamInfo").ToolTip="Manage parameters (Ctrl+I)";
            DrawSteps();Refresh();
        }
        void Refresh() {
            bool pending=Body!=baseline, editable=!running && !picking && !recording;
            Txt("Filename").Text=display+(Body==savedBody?"":"  *");Txt("Filename").ToolTip=file??"Unsaved workflow";
            foreach(var id in new[]{"New","Open","Save","Arguments","Custom","Record","Pick","Sample"}) Btn(id).IsEnabled=editable;
            Btn("ManageModules").IsEnabled=editable;
            Btn("Run").IsEnabled=running || (editable && !string.IsNullOrWhiteSpace(Body));
            Btn("Undo").IsEnabled=editable && (history.Count>0 || pending);
            Btn("Redo").IsEnabled=editable && !pending && redo.Count>0;
            Btn("ApplyCode").IsEnabled=editable && pending;
            Get<Panel>("Palette").IsEnabled=editable;
            Get<StackPanel>("Steps").IsEnabled=editable && !pending;
            code.IsReadOnly=!editable;
            Txt("CodeHint").Text=pending?"Unsaved code edits   ·   Ctrl+Enter to update workflow":"Ctrl+Enter to apply edits   ·   Shift+F5 for pipeline input";
        }
        bool UpdateSource(string source) {
            try {
                var doc=Workflow.Parse(source);
                if(doc.Original!=baseline) { history.Push(baseline);redo.Clear(); }
                Render(doc);Status("Workflow updated.");return true;
            } catch(Exception ex) {Error(ex.Message);return false;}
        }
        bool Apply() {return Body==baseline || UpdateSource(Body);}
        void Undo(bool forward) {
            if(Body!=baseline) {Render(document);return;}
            var from=forward?redo:history;
            if(from.Count==0) return;
            (forward?history:redo).Push(baseline);
            Render(Workflow.Parse(from.Pop()));Status(forward?"Redid edit.":"Undid edit.");
        }
        bool Confirm() {
            if (Body == savedBody) return true;
            var a = MessageBox.Show(ui, "Save changes to " + display + "?", Workflow.Title, MessageBoxButton.YesNoCancel);
            return a == MessageBoxResult.No || (a == MessageBoxResult.Yes && Save());
        }
        const string PsFilter = "PowerShell workflow (*.ps1)|*.ps1";
        void LoadFile(string action) {
            if (!Confirm()) return;
            try {
                if (action == "open") {
                    var d = new OpenFileDialog {Filter=PsFilter};
                    if (d.ShowDialog(ui) != true) return;
                    Load(Workflow.Unwrap(File.ReadAllText(d.FileName)), d.FileName, Path.GetFileName(d.FileName));
                    Status("Review the PowerShell before running. Only run trusted files.");
                } else {
                    bool sample = action == "sample";
                    Load(sample?Workflow.Sample:"",null,sample?"Names.ps1":"Untitled.ps1");
                    Status(sample?"Run the example with F5 or edit its parameters using Inputs.":"New workflow.");
                }
            } catch(Exception ex) { Error(ex.Message); }
        }
        bool Save() {
            if (!Apply()) return false;
            var d = new SaveFileDialog { Filter=PsFilter, FileName=display, DefaultExt=".ps1", AddExtension=true };
            if (file != null) d.InitialDirectory = Path.GetDirectoryName(file);
            if (d.ShowDialog(ui) != true) return false;
            try {
                File.WriteAllText(d.FileName, Workflow.Wrap(Body), new System.Text.UTF8Encoding(true));
                file = d.FileName; display = Path.GetFileName(file); savedBody = Body;
                Refresh(); Status("Saved " + file); return true;
            } catch(Exception ex) { Error(ex.Message); return false; }
        }
    }
}
