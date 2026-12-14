using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FlowShell {
    partial class Studio {
        static TextBlock Label(string text, double size, string ink, bool bold = false) {
            return new TextBlock { Text=text, FontSize=size, Foreground=Color(ink),
                VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis,
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal };
        }
        static TextBlock Icon(Activity style) {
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
                finally { SetHighlight(null);HighlightDrop(-1); }
            };
            el.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (!el.IsMouseCaptured) return;
                el.ReleaseMouseCapture(); e.Handled = true;
                if (el.IsMouseOver) click();
            };
        }

        void ListActivities() {
            var panel=Get<Panel>("Palette");panel.Children.Clear();
            string search=Get<TextBox>("Search").Text.Trim();
            var group=Get<ComboBox>("Category");
            Txt("SearchHint").Visibility=search==""?Visibility.Visible:Visibility.Collapsed;
            Btn("ClearSearch").Visibility=search==""?Visibility.Collapsed:Visibility.Visible;
            var available=(cmdletMode?Library.Cmdlets:Library.All).AsEnumerable();
            if(search.Length>0 && !cmdletMode && group.SelectedIndex==0) available=available.Concat(Library.Cmdlets);
            var matches=available.Where(a=>(cmdletMode || group.SelectedIndex<=0 || a.Group==(string)group.SelectedItem) &&
                (a.Label+" "+a.Group+" "+a.Template).IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            Txt("Total").Text=matches.Count.ToString();
            string prev="";
            foreach(var style in matches) {
                if(style.Group!=prev) {
                    prev=style.Group;
                    var section=Label(prev.ToUpperInvariant(),11,"#667893",true);
                    section.Margin=new Thickness(4,11,0,6);panel.Children.Add(section);
                }
                var stack=new DockPanel();
                stack.Children.Add(new Border{Width=27,Height=27,Background=Color(style.Fill),CornerRadius=new CornerRadius(6),Child=Icon(style)});
                var title=Label(style.Label,13,"#354563",true); title.Margin=new Thickness(9,0,0,0);stack.Children.Add(title);
                var tile=new Border{Child=stack,Padding=new Thickness(4),CornerRadius=new CornerRadius(6),Background=Brushes.Transparent,
                    ToolTip=style.Label+"\n"+new Step(style.Kind).Source,Focusable=true};
                tile.MouseEnter+=delegate {tile.Background=Color(style.Fill);};
                tile.MouseLeave+=delegate {tile.Background=Brushes.Transparent;};
                tile.KeyDown+=delegate(object sender, KeyEventArgs e) {if(e.Key==Key.Enter) Add(style.Kind,steps.Count);};
                EnableDrag(tile,new DragItem{Kind=style.Kind,Index=-1},delegate {Add(style.Kind,steps.Count);});
                panel.Children.Add(tile);
            }
            if(matches.Count==0) panel.Children.Add(Label("No activities found",13,"#667893"));
            Get<ScrollViewer>("ToolScroll").ScrollToHome();
        }
        bool cmdletMode;
        void SetLibrary(bool commands) {
            cmdletMode=commands;
            Btn("ActivitiesTab").Background=Color(commands?"White":"#EDEAFF");
            Btn("CommandsTab").Background=Color(commands?"#EDEAFF":"White");
            Get<ComboBox>("Category").Visibility=commands?Visibility.Collapsed:Visibility.Visible;
            Get<TextBox>("Search").Clear();ListActivities();
        }
        class Branch {
            public int Position,Field;
            public Border Zone;
        }
        Branch highlighted;
        Branch DropBranch(DragEventArgs e) {
            var el=e.OriginalSource as DependencyObject;
            while(el is Visual) {
                var border=el as Border;
                if(border!=null && border.Tag is Branch) return (Branch)border.Tag;
                el=VisualTreeHelper.GetParent(el);
            }
            return null;
        }
        void SetHighlight(Branch branch) {
            if(highlighted==branch) return;
            if(highlighted!=null) highlighted.Zone.Background=Color("#F3F1FE");
            highlighted=branch;
            if(branch!=null) branch.Zone.Background=Color("#DBD5FF");
        }
        void InsertNested(Branch branch,Step value,int from) {
            if(from==branch.Position) return;
            Change(delegate {
                var parent=steps[branch.Position];
                string nested="    "+value.Source.Replace("\n","\n    ");
                string existing=parent.Values[branch.Field];
                parent.Values[branch.Field]=existing==parent.Spec.Fields[branch.Field].Default ? nested : existing.TrimEnd()+"\n"+nested;
                if(from>=0) steps.RemoveAt(from);
            });
        }
        void InitCards() {
            Btn("ActivitiesTab").Content="Actions";
            Btn("CommandsTab").Content="Cmdlets";
            Btn("ActivitiesTab").Click+=delegate {SetLibrary(false);};
            Btn("CommandsTab").Click+=delegate {SetLibrary(true);};
            var combo=Get<ComboBox>("Category");
            combo.ItemsSource=new[]{"All categories"}.Concat(Library.All.Select(a=>a.Group).Distinct());
            combo.SelectedIndex=0;
            combo.SelectionChanged+=delegate {ListActivities();};
            Get<TextBox>("Search").TextChanged+=delegate {ListActivities();};
            Btn("ClearSearch").Click+=delegate {Get<TextBox>("Search").Clear();};
            ListActivities();
            var area = Get<ScrollViewer>("Scroll");
            area.AllowDrop = true; area.Background=Brushes.Transparent;
            area.PreviewDragOver += delegate(object sender,DragEventArgs e) {
                if (!e.Data.GetDataPresent(typeof(DragItem))) return;
                double y = e.GetPosition(area).Y;
                if (y < 24) area.LineUp();
                if (y > area.ActualHeight-24) area.LineDown();
                var branch=DropBranch(e);SetHighlight(branch);
                HighlightDrop(branch==null?InsertAt(e):-1);
                e.Effects=DragDropEffects.Move; e.Handled=true;
            };
            area.PreviewDrop += delegate(object sender,DragEventArgs e) {
                var drag = e.Data.GetData(typeof(DragItem)) as DragItem;
                if (drag == null) return;
                int pos=InsertAt(e);var branch=DropBranch(e);
                HighlightDrop(-1);e.Handled=true;
                ui.Dispatcher.BeginInvoke(new Action(delegate {
                    if(branch!=null) {
                        if(drag.Index>=0) InsertNested(branch,steps[drag.Index],drag.Index);
                        else Edit(new Step(drag.Kind),branch.Position,false,v=>InsertNested(branch,v,-1));
                    } else if(drag.Index<0) Add(drag.Kind,pos);
                    else Move(drag.Index,pos);
                }));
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
            // The insertion line sits between workflow cards.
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
            Get<StackPanel>("Empty").Visibility=steps.Count==0?Visibility.Visible:Visibility.Collapsed;
            for (int i=0; i<steps.Count; i++) {
                int n=i; var s=steps[i]; var style=s.Spec;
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
                var duplicate=new Button{Style=(Style)ui.FindResource("Plain"),Content="\uE8C8",FontFamily=new FontFamily("Segoe MDL2 Assets"),
                    Foreground=Color("#79859C"),ToolTip="Duplicate step",FontSize=13,Padding=new Thickness(6),VerticalAlignment=VerticalAlignment.Center};
                duplicate.Click+=delegate {Change(delegate {steps.Insert(n+1,s.Copy());});};
                DockPanel.SetDock(duplicate,Dock.Right);inside.Children.Add(duplicate);
                if(s.OutputName!=null) {
                    var send=new Button{Style=(Style)ui.FindResource("Plain"),Content="\uE72A",FontFamily=new FontFamily("Segoe MDL2 Assets"),
                        Foreground=Color("#5A47D2"),ToolTip="Insert Write output for $"+s.OutputName,FontSize=13,Padding=new Thickness(6),VerticalAlignment=VerticalAlignment.Center};
                    send.Click+=delegate {Change(delegate { steps.Insert(n+1,new Step("Out","$"+s.OutputName)); });};
                    DockPanel.SetDock(send,Dock.Right);inside.Children.Add(send);
                }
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
                    CornerRadius=new CornerRadius(9), Padding=new Thickness(12,9,7,9), MinHeight=68 };
                card.MouseEnter += delegate { card.BorderBrush=Color("#9B90EE"); };
                card.MouseLeave += delegate { card.BorderBrush=Color("#DCE2ED"); };
                var group=new StackPanel();group.Children.Add(inside);
                card.Child=group;
                if(s.Kind!="Script" && !s.Spec.IsCommand) {
                    for(int b=0;b<s.Spec.Fields.Length;b++) {
                        if(s.Spec.Fields[b].Type!='b') continue;
                        int field=b;
                        var zone=new Border{Background=Color("#F3F1FE"),Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,6,4,0),
                            CornerRadius=new CornerRadius(5),ToolTip=s.Values[b]};
                        zone.Tag=new Branch{Position=n,Field=field,Zone=zone};
                        string action=s.Values[b]==s.Spec.Fields[b].Default?"Drop to replace example":"Drop to append";
                        zone.Child=Label(s.Spec.Fields[b].Label+"   ·   "+action,12,"#5F4FC0",true);
                        zone.MouseLeftButtonUp+=delegate {Edit(s.Copy(),n,true);};
                        group.Children.Add(zone);
                    }
                }
                row.Children.Add(card);
                list.Children.Add(new Border{Child=row,Padding=new Thickness(0,5,0,5)});
            }
        }

        void Change(Action change) {
            change();
            if(!UpdateSource(document.Compose())) Render(Workflow.Parse(baseline));
        }
        void Move(int from,int to) {
            if(to>from) to--;
            if(from==to) return;
            Change(delegate {var s=steps[from];steps.RemoveAt(from);steps.Insert(to,s);});
        }
        void Add(string kind,int pos) {
            int before=steps.Count;
            if(!Apply()) return;
            pos=pos==before?steps.Count:Math.Min(pos,steps.Count);
            var step=new Step(kind);
            if(kind=="Out") {
                var last=steps.Take(pos).LastOrDefault(s=>s.OutputName!=null);
                if(last!=null) step.Values[0]="$"+last.OutputName;
            }
            Edit(step,pos,false);
        }
    }
}
