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

namespace FlowShell {
    public class OrderRecord {
        public string Order {get;set;}
        public string Customer {get;set;}
        public string Status {get;set;}
        public string Total {get;set;}
        public OrderRecord(string id, string customer, string status, string total) {
            Order = id; Customer = customer; Status = status; Total = total;
        }
    }
    partial class Studio {
        Window ui;
        TextBox code, output, filter;
        DataGrid grid;
        List<Step> steps = new List<Step>();
        Stack<string> history = new Stack<string>();
        string savedBody = "", file, baseline = "";
        bool recording, updating, running, testing;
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
                var app = new Application();
                var editor = new Studio(test);
                if (test) editor.Test(args[1]);
                return app.Run(editor.ui);
            } catch(Exception ex) {
                if (test) File.WriteAllText(Path.Combine(args[1], "failure.txt"), ex.ToString());
                else MessageBox.Show(ex.ToString(), "FlowShell");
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
            code = Get<TextBox>("Code"); output = Get<TextBox>("Output"); filter = Get<TextBox>(Workflow.Search);
            grid = Get<DataGrid>(Workflow.Table);
            InitOrders(); InitCards();
            Btn("Record").Click += delegate { ToggleRecording(); };
            Btn("Undo").Click += delegate { Undo(); };
            Btn("New").Click += delegate { LoadFile("new"); };
            Btn("Demo").Click += delegate { LoadFile("sample"); };
            Btn("Open").Click += delegate { LoadFile("open"); };
            Btn("Save").Click += delegate { Save(); };
            Btn("Run").Click += delegate { RunOrStop(); };
            Btn("Pick").Click += delegate { Pick(); };
            Btn("CodeTab").Click += delegate { ShowCode(true); };
            Btn("OutputTab").Click += delegate { ShowCode(false); };
            Btn("ApplyCode").Click += delegate { Apply(); };
            code.TextChanged += delegate { if (!updating) Refresh(); };
            ui.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (picking) return;
                if (e.Key == Key.F5) RunOrStop();
                else if (running || recording || Keyboard.Modifiers != ModifierKeys.Control) return;
                else if (e.Key == Key.S) Save();
                else if (e.Key == Key.O) LoadFile("open");
                else if (e.Key == Key.N) LoadFile("new");
                else if (e.Key == Key.Enter) Apply();
                else if (e.Key == Key.Z && !(Keyboard.FocusedElement is TextBox)) Undo();
                else return;
                e.Handled = true;
            };
            ui.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (testing) return;
                if (picking) { EndPick(); e.Cancel = true; return; }
                if (running) { Error("Stop the running workflow first."); e.Cancel = true; return; }
                if (recording) ToggleRecording();
                e.Cancel = !Confirm();
            };
            output.Text = "Run a workflow to see its PowerShell output here.";
            Load(Workflow.Body(Workflow.Sample()), null, "Pending orders.ps1");
            Status("Ready   /   Run the example to extract pending orders, or choose New to start recording.");
        }

        readonly OrderRecord[] orders = {
            new OrderRecord("SO-1042", "Northline Supply", "Pending", "$1,240.00"),
            new OrderRecord("SO-1043", "Maple & Co.", "Shipped", "$385.50"),
            new OrderRecord("SO-1044", "Studio Alder", "Pending", "$720.00"),
            new OrderRecord("SO-1045", "Cedar Works", "Paid", "$2,150.00"),
            new OrderRecord("SO-1046", "Parkside Goods", "Pending", "$468.75"),
            new OrderRecord("SO-1047", "Riverbend Ltd.", "Paid", "$994.00")
        };
        void InitOrders() {
            filter.TextChanged += delegate {
                Txt("Placeholder").Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (recording) {
                    var last = steps.LastOrDefault();
                    if (steps.Count > recordStart && last.Kind == "Text" && last.Target == Workflow.Search) {
                        last.Value = filter.Text;
                        Render(Workflow.Body(steps));
                    } else Record(new Step("Text", Workflow.Search, filter.Text));
                }
            };
            filter.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { Filter(); e.Handled = true; } };
            Btn(Workflow.Apply).Click += delegate { Filter(); };
            Btn(Workflow.Reset).Click += delegate {
                if (recording) Record(new Step("Click", Workflow.Reset));
                ResetOrders();
            };
            grid.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (!recording || e.OriginalSource is System.Windows.Controls.Primitives.Thumb) return;
                Record(new Step("Table", Workflow.Table, "rows"));
                Status("Table added as $rows. Stop recording to add an output step.");
                e.Handled = true;
            };
            ResetOrders();
        }
        void ResetOrders() {
            bool was = recording;
            recording = false;
            filter.Clear();
            grid.ItemsSource = orders;
            Txt("NoRows").Visibility = Visibility.Collapsed;
            recording = was;
        }
        void Filter() {
            if (recording) Record(new Step("Click", Workflow.Apply));
            var list = orders.Where(o => (o.Order + " " + o.Customer + " " + o.Status).IndexOf(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            grid.ItemsSource = list;
            Txt("NoRows").Visibility = list.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        int recordStart;
        void ToggleRecording() {
            if (!Apply()) return;
            recording = !recording;
            if (recording) {
                recordStart = steps.Count;
                if (filter.Text.Length > 0) Record(new Step("Text",Workflow.Search,filter.Text));
                ShowCode(true);
                filter.Focus(); filter.SelectAll();
                Status("Recording Order desk only. New actions are appended to the workflow.");
            } else {
                if (steps.Count > recordStart && steps.Last().Kind == "Table") Record(new Step("Code", "", "$rows | Format-Table -AutoSize"));
                Status("Recording stopped. Added " + (steps.Count - recordStart) + " steps.");
            }
            Txt("Hint").Text = recording ? "Recording here only. Type a filter, click Filter, then click anywhere in the grid." :
                "Try Record, type a status, click Filter, then click the table to extract it.";
            Txt("RecordText").Text = recording ? "Stop recording" : "Record";
            Btn("Record").Background = Color(recording ? "#FFE9ED" : "White");
            Get<Border>("GridBox").BorderBrush = Color(recording ? "#ED576B" : "#E1E6EF");
            grid.Cursor = recording ? Cursors.Cross : Cursors.Arrow;
            grid.ToolTip = recording ? "Click to extract all matching rows into $rows" : null;
            Refresh();
        }
        void Record(Step s) {
            if (steps.Count == recordStart) history.Push(baseline);
            steps.Add(s); Render(Workflow.Body(steps));
            Get<ScrollViewer>("Scroll").ScrollToEnd();
        }
        string display;
        string Body { get { return Workflow.Normalize(code.Text); } }
        void Load(string source, string path, string name) {
            var parsed = Workflow.Parse(source);
            file = path; display = name; savedBody = source;
            history.Clear(); steps = parsed; Render(source);
            ShowCode(true);
        }
        void Render(string body) {
            baseline = body;
            updating = true;
            if (Body != body) code.Text = body.Replace("\n", "\r\n");
            updating = false;
            DrawSteps();
            Refresh();
        }
        void Refresh() {
            bool pending = Body != baseline;
            bool editable = !running && !recording && !picking;
            Txt("Filename").Text = display + (Body == savedBody ? "" : "  *");
            Txt("Filename").ToolTip = file ?? "Unsaved example or draft";
            foreach (var name in new[]{"New","Demo","Open","Save","Pick"}) Btn(name).IsEnabled = editable;
            Btn("Record").IsEnabled = !running && !picking;
            Btn("Run").IsEnabled = running || (editable && !string.IsNullOrWhiteSpace(code.Text));
            Btn("Undo").IsEnabled = editable && (history.Count > 0 || pending);
            Btn("ApplyCode").IsEnabled = editable && pending;
            Get<System.Windows.Controls.Primitives.UniformGrid>("Palette").IsEnabled = editable;
            Get<StackPanel>("Steps").IsEnabled = editable && !pending;
            code.IsReadOnly = !editable;
            Txt("CodeHint").Text = code.Visibility == Visibility.Visible ?
                (pending ? "Code changed. Apply code to refresh the cards, or Undo to discard edits." :
                 "Edit actions here  ·  Ctrl+Enter to apply  ·  Helpers included in saved .ps1") :
                (running ? "Running in a separate PowerShell process…" : "Output from the last run");
        }
        void ShowCode(bool show) {
            code.Visibility = Btn("ApplyCode").Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            output.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            Btn("CodeTab").Background = Color(show ? "#2D3C59" : "Transparent");
            Btn("OutputTab").Background = Color(!show ? "#2D3C59" : "Transparent");
            Btn("CodeTab").Foreground = Color(show ? "White" : "#A9B9D0");
            Btn("OutputTab").Foreground = Color(!show ? "White" : "#A9B9D0");
            Refresh();
        }
        bool Apply() {
            if (Body == baseline) return true;
            try {
                var parsed = Workflow.Parse(Body);
                history.Push(baseline); steps = parsed; Render(Body); Status("Applied PowerShell changes.");
                return true;
            } catch(Exception ex) { ShowCode(true); Error(ex.Message); return false; }
        }
        void Undo() {
            var s = Body != baseline || history.Count == 0 ? baseline : history.Pop();
            steps = Workflow.Parse(s); Render(s); ShowCode(true); Status("Undid workflow edit.");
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
                    Load(sample ? Workflow.Body(Workflow.Sample()) : "", null, sample ? "Pending orders.ps1" : "Untitled.ps1");
                    ResetOrders();
                    Status(sample ? "Example loaded." : "Empty workflow. Try Record or Pick element.");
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
