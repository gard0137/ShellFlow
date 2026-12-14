using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FlowShell {
    partial class Studio {
        class ActionStyle {
            public string Kind, Name, Icon, Ink, Fill;
            public ActionStyle(string kind, string name, string icon, string ink, string fill) {
                Kind=kind; Name=name; Icon=icon; Ink=ink; Fill=fill;
            }
        }
        ActionStyle[] styles = {
            new ActionStyle("Text","Set text","\uE8D2","#246BB7","#E4F1FF"),
            new ActionStyle("Click","Click","\uE962","#7450C3","#F0EAFE"),
            new ActionStyle("Table","Table","\uE80A","#007C69","#DCF6F0"),
            new ActionStyle("Wait","Wait","\uE823","#AC640F","#FFF1DB"),
            new ActionStyle("Code","Script","\uE756","#445779","#E9EEF8")
        };
        static TextBlock Label(string text, double size, string ink, bool bold = false) {
            return new TextBlock { Text=text, FontSize=size, Foreground=Color(ink),
                VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis,
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal };
        }
        static TextBlock Icon(ActionStyle style) {
            var t = Label(style.Icon, 17, style.Ink);
            t.FontFamily = new FontFamily("Segoe MDL2 Assets"); t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }
        class DragItem { public int Index; public string Kind; }
        void EnableDrag(FrameworkElement el, DragItem payload, Action click) {
            Point down = new Point();
            el.Cursor = Cursors.Hand;
            el.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                down = e.GetPosition(ui); el.CaptureMouse(); e.Handled = true;
            };
            el.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (!el.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(ui)-down).Length < 6) return;
                el.ReleaseMouseCapture();
                try { DragDrop.DoDragDrop(el, new DataObject(typeof(DragItem),payload),DragDropEffects.Move); }
                finally { HighlightDrop(-1); }
            };
            el.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (!el.IsMouseCaptured) return;
                el.ReleaseMouseCapture(); e.Handled = true;
                if (el.IsMouseOver) click();
            };
        }
        void InitCards() {
            var panel = Get<Panel>("Palette");
            foreach (var style in styles) {
                var stack = new StackPanel();
                stack.Children.Add(Icon(style));
                var name = Label(style.Name,12,"#45536B",true);
                name.HorizontalAlignment=HorizontalAlignment.Center;
                name.Margin=new Thickness(0,5,0,0); stack.Children.Add(name);
                var tile = new Border { Child=stack, Padding=new Thickness(0,9,0,7), CornerRadius=new CornerRadius(7),
                    Margin=new Thickness(3,0,3,0), Background=Color("#F6F8FC"), ToolTip="Click or drag to add " + style.Name };
                tile.MouseEnter += delegate { tile.Background=Color(style.Fill); };
                tile.MouseLeave += delegate { tile.Background=Color("#F6F8FC"); };
                EnableDrag(tile,new DragItem{Kind=style.Kind,Index=-1},delegate { Add(style.Kind, steps.Count); });
                panel.Children.Add(tile);
            }
            var area = Get<ScrollViewer>("Scroll");
            area.AllowDrop = true; area.Background=Brushes.Transparent;
            area.PreviewDragOver += delegate(object sender,DragEventArgs e) {
                if (!e.Data.GetDataPresent(typeof(DragItem))) return;
                double y = e.GetPosition(area).Y;
                if (y < 24) area.LineUp();
                if (y > area.ActualHeight-24) area.LineDown();
                HighlightDrop(InsertAt(e));
                e.Effects=DragDropEffects.Move; e.Handled=true;
            };
            area.PreviewDrop += delegate(object sender,DragEventArgs e) {
                var drag = e.Data.GetData(typeof(DragItem)) as DragItem;
                if (drag == null) return;
                int pos = InsertAt(e); HighlightDrop(-1);
                e.Handled=true;
                if (drag.Index < 0) Add(drag.Kind,pos);
                else Move(drag.Index,pos);
            };
        }
        int InsertAt(DragEventArgs e) {
            var list = Get<StackPanel>("Steps");
            int index=0;
            foreach(FrameworkElement child in list.Children) {
                if (e.GetPosition(child).Y < child.ActualHeight/2) break;
                index++;
            }
            return index;
        }
        void HighlightDrop(int index) {
            var list=Get<StackPanel>("Steps");
            for(int i=0;i<list.Children.Count;i++) {
                var line=(Border)list.Children[i];
                line.BorderBrush=Color("#6A55E8");
                line.BorderThickness=new Thickness(0,index==i?2:0,0,index==list.Children.Count && i==index-1?2:0);
                line.Padding=new Thickness(0,index==i?3:5,0,index==list.Children.Count && i==index-1?3:5);
            }
        }
        void DrawSteps() {
            var list=Get<StackPanel>("Steps"); list.Children.Clear();
            Txt("Count").Text=steps.Count.ToString();
            Txt("Empty").Visibility=steps.Count==0?Visibility.Visible:Visibility.Collapsed;
            for (int i=0; i<steps.Count; i++) {
                int n=i; var s=steps[i]; var style=styles.First(a=>a.Kind==s.Kind);
                var row=new DockPanel();
                var rail = new Grid { Width=32, Margin=new Thickness(0,0,9,0) };
                rail.Children.Add(new Border { Background=Color("#DCE2EE"),Width=2,
                    Margin=new Thickness(0, n==0?32:-6,0,n==steps.Count-1?32:-6) });
                rail.Children.Add(new Border { Width=26, Height=26, Background=Brushes.White, BorderThickness=new Thickness(1),
                    BorderBrush=Color("#DAE0ED"), CornerRadius=new CornerRadius(13),
                    Child=new TextBlock {Text=(n+1).ToString(),HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center,Foreground=Color("#667692"),FontSize=12,FontWeight=FontWeights.SemiBold} });
                row.Children.Add(rail);
                var inside = new DockPanel();
                var remove=new Button {Style=(Style)ui.FindResource("Plain"), Content="\uE711", FontFamily=new FontFamily("Segoe MDL2 Assets"),
                    Foreground=Color("#79859C"), ToolTip="Remove step", FontSize=11, Padding=new Thickness(8), VerticalAlignment=VerticalAlignment.Center};
                remove.Click += delegate { Change(delegate { steps.RemoveAt(n); }); };
                DockPanel.SetDock(remove,Dock.Right); inside.Children.Add(remove);
                var main=new DockPanel{ Background=Brushes.Transparent, ToolTip=s.Source };
                main.Children.Add(new TextBlock {Text="\uE700",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=12,
                    VerticalAlignment=VerticalAlignment.Center, Foreground=Color("#A3AEC1"),Margin=new Thickness(0,0,10,0)});
                main.Children.Add(new Border { Child=Icon(style),Width=36,Height=36,CornerRadius=new CornerRadius(8),
                    Background=Color(style.Fill), Margin=new Thickness(0,0,11,0) });
                var desc=new StackPanel{ VerticalAlignment=VerticalAlignment.Center };
                desc.Children.Add(Label(s.Label,14,"#263550",true));
                var detail=Label(s.Detail,12,"#60708A"); detail.Margin=new Thickness(0,3,0,0);
                desc.Children.Add(detail); main.Children.Add(desc);
                EnableDrag(main,new DragItem{Index=n},delegate { Edit(s.Copy(),n,true); });
                inside.Children.Add(main);
                var card=new Border { Background=Brushes.White, BorderBrush=Color("#DCE2ED"), BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(9), Padding=new Thickness(12,9,7,9), MinHeight=68, Child=inside };
                card.MouseEnter += delegate { card.BorderBrush=Color("#9B90EE"); };
                card.MouseLeave += delegate { card.BorderBrush=Color("#DCE2ED"); };
                row.Children.Add(card);
                list.Children.Add(new Border{Child=row,Padding=new Thickness(0,5,0,5)});
            }
        }
        void Change(Action change) {
            string before=baseline;
            change();
            string next=Workflow.Body(steps);
            try { Workflow.Parse(next); }
            catch(Exception ex) { steps=Workflow.Parse(before); Render(before); Error(ex.Message); return; }
            history.Push(before); Render(next); ShowCode(true); Status("Workflow updated.");
        }
        void Move(int from,int to) {
            if (to > from) to--;
            if (from == to) return;
            Change(delegate { var s=steps[from]; steps.RemoveAt(from); steps.Insert(to,s); });
        }
        void Add(string kind,int position) {
            if (!Apply()) return;
            string id=kind=="Text"?Workflow.Search:kind=="Click"?Workflow.Apply:kind=="Table"?Workflow.Table:"";
            string val=kind=="Text"?"Pending":kind=="Table"?"rows":kind=="Wait"?"500":kind=="Code"?"$rows | Format-Table -AutoSize":"";
            Edit(new Step(kind,id,val), Math.Min(position,steps.Count),false);
        }
        void Edit(Step s,int position,bool replace) {
            var box = new StackPanel { Margin=new Thickness(22) };
            var dialog=new Window {Owner=ui,Title=(replace?"Edit ":"Add ")+s.Label,Content=box,Width=s.Kind=="Code"?640:480,
                ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                SizeToContent=SizeToContent.Height,Background=Brushes.White,Resources=ui.Resources };
            box.Children.Add(Label(dialog.Title,20,"#192B46",true));
            Func<string,string,TextBox> field=delegate(string label,string value) {
                var title=Label(label,13,"#51617B",true); title.Margin=new Thickness(0,13,0,5); box.Children.Add(title);
                var input=new TextBox {Text=value,FontSize=14}; box.Children.Add(input); return input;
            };
            TextBox window=null,target=null,valueBox=null;
            ComboBox selector=null;
            if (s.HasTarget) {
                window=field("Exact window title",s.Window);
                selector=new ComboBox {ItemsSource=new[]{"Automation ID","Accessible name"},SelectedIndex=s.Selector=="Id"?0:1,
                    Padding=new Thickness(8,5,8,5), Margin=new Thickness(0,14,0,0)};
                box.Children.Add(selector);
                target=field("Control identifier",s.Target);
            }
            if (s.Kind!="Click") {
                valueBox=field(s.Kind=="Code"?"PowerShell statements":s.Kind=="Wait"?"Milliseconds":s.Kind=="Text"?"Text to enter (saved as plain text)":"Store rows in variable (omit $)",s.Value);
                if (s.Kind=="Code") {
                    valueBox.AcceptsReturn=true; valueBox.AcceptsTab=true; valueBox.Height=220; valueBox.FontFamily=new FontFamily("Consolas");
                    valueBox.VerticalContentAlignment=VerticalAlignment.Top;
                    valueBox.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto; valueBox.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
                }
            }
            var bar=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,22,0,0)};
            bar.Children.Add(new Button{Content="Cancel", IsCancel=true, Margin=new Thickness(0,0,8,0)});
            var done=new Button {Content=replace?"Update step":"Add step", Style=(Style)ui.FindResource("Primary"), IsDefault=s.Kind!="Code"};
            done.Click+=delegate {
                if (window!=null) { s.Window=window.Text; s.Target=target.Text; s.Selector=selector.SelectedIndex==0?"Id":"Name"; }
                if (valueBox!=null) s.Value=Workflow.Normalize(valueBox.Text);
                s.Original=null;
                try { s.Validate(); Workflow.Parse(s.Source); dialog.DialogResult=true; }
                catch(Exception ex) { MessageBox.Show(dialog,ex.Message,"Check step"); }
            };
            bar.Children.Add(done);box.Children.Add(bar);
            dialog.Loaded+=delegate {var input=valueBox??target; input.Focus(); input.SelectAll();};
            if (dialog.ShowDialog()!=true) return;
            Change(delegate { if(replace) steps[position]=s; else steps.Insert(position,s); });
            if (position==steps.Count-1) Get<ScrollViewer>("Scroll").ScrollToEnd();
        }
    }
}
