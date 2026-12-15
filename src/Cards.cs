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
        class DragItem { public int Index; public string Kind; public Branch From; }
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
                finally { Highlight(null,-1); }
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
            var terms=search.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            var matches=available.Where(a=>(group.SelectedIndex<=0 || a.Group==(string)group.SelectedItem) &&
                terms.All(t=>a.SearchText.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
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
                    ToolTip=style.IsCommand?style.Label+"\n"+CmdCall.Modules[style.Kind]+" · "+CmdCall.Kinds[style.Kind]:
                        style.Label+"\n"+new Step(style.Kind).Source,Focusable=true};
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
            var combo=Get<ComboBox>("Category");
            combo.ItemsSource=new[]{commands?"All modules":"All categories"}.Concat(
                (commands?Library.Cmdlets:Library.All).Select(a=>a.Group).Distinct().OrderBy(g=>g));
            combo.SelectedIndex=0;
            Txt("SearchHint").Text=commands?"Find command":"Find activity";
            Get<TextBox>("Search").Clear();ListActivities();
        }

        // Every branch is a separate drop target with its own ordered cards.
        // Only touched branches are serialized back up to the workflow.
        class Branch {
            public Branch Parent;
            public Step Owner;
            public int Field,Depth;
            public List<Step> Items;
            public StackPanel Panel;
            public Border Zone;
            public int RootIndex(int index) {
                return Parent==null?index:Parent.RootIndex(Parent.Items.IndexOf(Owner));
            }
            public bool ContainsAncestor(Step moving) {
                for(var lane=this;lane!=null;lane=lane.Parent) if(lane.Owner==moving) return true;
                return false;
            }
            public void Sync() {
                if(Parent==null) return;
                Owner.Values[Field]=BlockText(string.Join("\n",Items.Select(s=>s.Source)),true);
                Owner.Original=null;
                Parent.Sync();
            }
        }
        static string BlockText(string text,bool indent) {
            if(string.IsNullOrEmpty(text)) return "";
            // Indent code without changing text inside multi-line strings or here-strings.
            System.Management.Automation.Language.Token[] tokens;
            System.Management.Automation.Language.ParseError[] errors;
            System.Management.Automation.Language.Parser.ParseInput(text,out tokens,out errors);
            var literalLines=new HashSet<int>();
            foreach(var token in tokens) {
                if(token.Extent.StartLineNumber==token.Extent.EndLineNumber || token.Kind==System.Management.Automation.Language.TokenKind.NewLine) continue;
                for(int line=token.Extent.StartLineNumber+1;line<=token.Extent.EndLineNumber;line++) literalLines.Add(line);
            }
            return string.Join("\n",text.Split('\n').Select((line,i)=>literalLines.Contains(i+1) || line.Length==0 ? line :
                indent?"    "+line:line.StartsWith("    ")?line.Substring(4):line));
        }
        Branch root,highlighted;
        readonly List<Branch> lanes=new List<Branch>();
        Branch DropBranch(DragEventArgs e) {
            var el=e.OriginalSource as DependencyObject;
            while(el is Visual) {
                var control=el as FrameworkElement;
                if(control!=null && control.Tag is Branch) return (Branch)control.Tag;
                el=VisualTreeHelper.GetParent(el);
            }
            return root;
        }
        static int InsertAt(Branch lane,DragEventArgs e) {
            int index=0;
            foreach(FrameworkElement child in lane.Panel.Children) {
                if(e.GetPosition(child).Y<child.ActualHeight/2) break;
                index++;
            }
            return index;
        }
        void Highlight(Branch lane,int index) {
            if(highlighted!=null) {
                if(highlighted.Zone!=null) highlighted.Zone.Background=Color("#F4F3FD");
                foreach(Border child in highlighted.Panel.Children) {
                    child.BorderThickness=new Thickness(0);child.Padding=new Thickness(0,4,0,4);
                }
            }
            highlighted=lane;
            if(lane==null) return;
            if(lane.Zone!=null) lane.Zone.Background=Color("#E5E0FF");
            int n=lane.Items.Count;
            if(n==0) return;
            var row=(Border)lane.Panel.Children[Math.Min(index,n-1)];
            row.BorderThickness=new Thickness(0,index<n?2:0,0,index==n?2:0);
            row.Padding=new Thickness(0,index<n?2:4,0,index==n?2:4);
        }
        void InsertIn(Branch lane,int pos,Step value) {
            Change(delegate {lane.Items.Insert(pos,value);lane.Sync();});
        }
        void MoveCard(Branch from,int index,Branch to,int pos) {
            var step=from.Items[index];
            if(to.ContainsAncestor(step)) {Status("A step cannot contain itself.",true);return;}
            if(from==to && pos>index) pos--;
            if(from==to && index==pos) return;
            Change(delegate {
                from.Items.RemoveAt(index);to.Items.Insert(pos,step);
                from.Sync();to.Sync();
            });
        }
        IEnumerable<string> localVariables=Enumerable.Empty<string>();
        void EditAt(Branch lane,int pos,Step step,bool replace) {
            int index=pos;
            Action<Step> finishEdit=delegate(Step edited) {
                Change(delegate {
                    if(replace) lane.Items[index]=edited;
                    else lane.Items.Insert(index,edited);
                    lane.Sync();
                });
            };
            var locals=new List<string>();
            for(var part=lane;part.Parent!=null;part=part.Parent) {
                if(part.Owner.Kind=="For" || part.Owner.Kind=="Repeat") locals.Add("$"+part.Owner.Values[0]);
                locals.AddRange(part.Items.Take(pos).Where(v=>v.OutputName!=null).Select(v=>"$"+v.OutputName));
                pos=part.Parent.Items.IndexOf(part.Owner);
            }
            localVariables=locals;
            try {Edit(step,pos,replace,finishEdit);}
            finally {localVariables=Enumerable.Empty<string>();}
        }
        void InitCards() {
            Btn("ActivitiesTab").Content="Actions";
            Btn("CommandsTab").Content="Commands";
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
                var lane=DropBranch(e);
                Highlight(lane,InsertAt(lane,e));
                e.Effects=DragDropEffects.Move;e.Handled=true;
            };
            area.PreviewDrop+=delegate(object sender,DragEventArgs e) {
                var drag=e.Data.GetData(typeof(DragItem)) as DragItem;
                if(drag==null) return;
                var lane=DropBranch(e);int pos=InsertAt(lane,e);
                Highlight(null,-1);e.Handled=true;
                ui.Dispatcher.BeginInvoke(new Action(delegate {
                    if(drag.Index>=0) MoveCard(drag.From,drag.Index,lane,pos);
                    else if(lane==root) Add(drag.Kind,pos);
                    else EditAt(lane,pos,new Step(drag.Kind),false);
                }));
            };
        }
        void DrawSteps() {
            lanes.Clear();highlighted=null;
            var list=Get<StackPanel>("Steps");list.Children.Clear();
            root=new Branch{Panel=list,Items=steps};
            DrawLane(root);
            list.MinWidth=296+lanes.Max(l=>l.Depth)*31;
            Txt("Count").Text=lanes.Sum(l=>l.Items.Count).ToString();
            Get<StackPanel>("Empty").Visibility=steps.Count==0?Visibility.Visible:Visibility.Collapsed;
        }
        void DrawLane(Branch lane) {
            lanes.Add(lane);lane.Panel.Tag=lane;
            bool nested=lane.Parent!=null;
            for(int i=0;i<lane.Items.Count;i++) {
                int n=i;var s=lane.Items[i];var style=s.Spec;
                var row=new DockPanel();
                if(!nested) {
                var rail = new Grid { Width=32, Margin=new Thickness(0,0,9,0) };
                rail.Children.Add(new Border { Background=Color("#DCE2EE"),Width=2,
                    Margin=new Thickness(0, n==0?32:-6,0,n==steps.Count-1?32:-6) });
                rail.Children.Add(new Border { Width=26, Height=26, Background=Brushes.White, BorderThickness=new Thickness(1),
                    BorderBrush=Color("#DAE0ED"), CornerRadius=new CornerRadius(13),
                    Child=new TextBlock {Text=(n+1).ToString(),HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center,Foreground=Color("#667692"),FontSize=12,FontWeight=FontWeights.SemiBold} });
                row.Children.Add(rail);
                }
                var inside = new DockPanel();
                var remove=new Button {Style=(Style)ui.FindResource("Plain"), Content="\uE711", FontFamily=new FontFamily("Segoe MDL2 Assets"),
                    Foreground=Color("#79859C"), ToolTip="Remove step", FontSize=11, Padding=new Thickness(8), VerticalAlignment=VerticalAlignment.Center};
                remove.Click += delegate { Change(delegate { lane.Items.RemoveAt(n);lane.Sync(); }); };
                DockPanel.SetDock(remove,Dock.Right); inside.Children.Add(remove);
                var duplicate=new Button{Style=(Style)ui.FindResource("Plain"),Content="\uE8C8",FontFamily=new FontFamily("Segoe MDL2 Assets"),
                    Foreground=Color("#79859C"),ToolTip="Duplicate step",FontSize=13,Padding=new Thickness(6),VerticalAlignment=VerticalAlignment.Center};
                duplicate.Click+=delegate {InsertIn(lane,n+1,s.Copy());};
                DockPanel.SetDock(duplicate,Dock.Right);inside.Children.Add(duplicate);
                if(s.OutputName!=null) {
                    var send=new Button{Style=(Style)ui.FindResource("Plain"),Content="\uE72A",FontFamily=new FontFamily("Segoe MDL2 Assets"),
                        Foreground=Color("#5A47D2"),ToolTip="Insert Write output for $"+s.OutputName,FontSize=13,Padding=new Thickness(6),VerticalAlignment=VerticalAlignment.Center};
                    send.Click+=delegate {InsertIn(lane,n+1,new Step("Out","$"+s.OutputName));};
                    DockPanel.SetDock(send,Dock.Right);inside.Children.Add(send);
                }
                var main=new DockPanel{ Background=Brushes.Transparent, ToolTip=s.Source };
                if(!nested) main.Children.Add(new TextBlock {Text="\uE700",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=12,
                    VerticalAlignment=VerticalAlignment.Center, Foreground=Color("#A3AEC1"),Margin=new Thickness(0,0,10,0)});
                main.Children.Add(new Border { Child=Icon(style),Width=nested?28:36,Height=nested?28:36,CornerRadius=new CornerRadius(8),
                    Background=Color(style.Fill), Margin=new Thickness(0,0,11,0) });
                var desc=new StackPanel{ VerticalAlignment=VerticalAlignment.Center };
                desc.Children.Add(Label(s.Label,14,"#263550",true));
                var detail=Label(s.Detail,12,"#60708A"); detail.Margin=new Thickness(0,3,0,0);
                desc.Children.Add(detail); main.Children.Add(desc);
                EnableDrag(main,new DragItem{Index=n,From=lane},delegate { EditAt(lane,n,s.Copy(),true); });
                inside.Children.Add(main);
                var card=new Border { Background=Brushes.White, BorderBrush=Color("#DCE2ED"), BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(9), Padding=nested?new Thickness(6,7,3,7):new Thickness(10,9,6,9), MinHeight=nested?52:64 };
                card.MouseEnter += delegate { card.BorderBrush=Color("#9B90EE"); };
                card.MouseLeave += delegate { card.BorderBrush=Color("#DCE2ED"); };
                var group=new StackPanel();group.Children.Add(inside);
                card.Child=group;

                if(s.Kind!="Script" && !s.Spec.IsCommand && lane.Depth<24) {
                    for(int b=0;b<s.Spec.Fields.Length;b++) {
                        if(s.Spec.Fields[b].Type!='b') continue;
                        var contents=BlockText(s.Values[b],false);
                        List<Step> kids;
                        try {
                            var block=Workflow.Parse(contents);
                            kids=block.Parameters==null?block.Steps:new List<Step>{new Step("Script",contents)};
                        }
                        catch(Exception) {kids=new List<Step>{new Step("Script",contents)};}
                        var zone=new Border{Background=Color("#F4F3FD"),Padding=new Thickness(6,5,5,4),
                            Margin=new Thickness(0,7,0,0),BorderBrush=Color("#A092ED"),BorderThickness=new Thickness(2,0,0,0),CornerRadius=new CornerRadius(4)};
                        var body=new StackPanel();
                        var inner=new Branch{Parent=lane,Owner=s,Field=b,Zone=zone,Items=kids,Panel=new StackPanel(),Depth=lane.Depth+1};
                        zone.Tag=inner;zone.Child=body;
                        string label=s.Spec.Fields[b].Label;
                        var bar=new DockPanel{Margin=new Thickness(3,1,3,2)};
                        var hint=Label(kids.Count==0?"Drop action here":kids.Count.ToString(),11,"#766DAC");
                        DockPanel.SetDock(hint,Dock.Right);bar.Children.Add(hint);
                        bar.Children.Add(Label(label,12,"#5844BB",true));
                        body.Children.Add(bar);body.Children.Add(inner.Panel);
                        group.Children.Add(zone);DrawLane(inner);
                    }
                }
                row.Children.Add(card);
                lane.Panel.Children.Add(new Border{Child=row,Padding=new Thickness(0,4,0,4),BorderBrush=Color("#6753DF")});
            }
        }
        void Change(Action change) {
            change();
            if(!UpdateSource(document.Compose())) Render(Workflow.Parse(baseline));
        }
        void Move(int from,int to) {MoveCard(root,from,root,to);}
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
