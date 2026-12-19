using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.RegularExpressions;
using System.Management.Automation.Language;
using Microsoft.Win32;

namespace ShellFlow {
    partial class Studio {
        class Form {
            public Window Window;
            public StackPanel Fields=new StackPanel();
            public Button Submit;
            public Func<bool> Accept;
            public Form(Studio editor,string title,string submit,int width=530) {
                var layout=new DockPanel{Margin=new Thickness(22)};
                Window=new Window {Title=title,Owner=editor.ui,Content=layout,Width=width,
                    MaxHeight=Math.Max(380,SystemParameters.WorkArea.Height-70),ShowInTaskbar=false,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,Resources=editor.ui.Resources,
                    Background=Brushes.White,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize};
                var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,18,0,0),HorizontalAlignment=HorizontalAlignment.Right};
                bar.Children.Add(new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,8,0)});
                Submit=new Button{Content=submit,IsDefault=true,Style=(Style)Window.FindResource("Primary")};
                bar.Children.Add(Submit);DockPanel.SetDock(bar,Dock.Bottom);layout.Children.Add(bar);
                Submit.Click+=delegate {
                    try {if(Accept==null || Accept()) Window.DialogResult=true;}
                    catch(Exception ex) {MessageBox.Show(Window,ex.Message,"Check input",MessageBoxButton.OK,MessageBoxImage.Warning);}
                };
                var heading=Label(title,20,"#233353",true);heading.Margin=new Thickness(0,0,0,6);
                DockPanel.SetDock(heading,Dock.Top);layout.Children.Add(heading);
                layout.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=Fields});
            }
            public void Note(string text) {
                Fields.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Color("#647592"),FontSize=13,Margin=new Thickness(0,4,0,6)});
            }
            public void Caption(string title) {
                var t=Label(title,13,"#374967",true);t.Margin=new Thickness(0,10,0,4);Fields.Children.Add(t);
            }
            public TextBox Input(string title,string text="",int height=0) {
                Caption(title);var b=Box(text);
                if(height>0) {
                    b.Height=height;b.AcceptsReturn=true;b.AcceptsTab=true;b.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
                    b.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;b.VerticalContentAlignment=VerticalAlignment.Top;
                    b.FontFamily=new FontFamily("Consolas");Submit.IsDefault=false;
                }
                Fields.Children.Add(b);return b;
            }
            public bool Show() {return Window.ShowDialog()==true;}
        }
        static TextBox Box(string text) {
            return new TextBox{Text=text.Replace("\n","\r\n"),FontSize=14,MinHeight=33};
        }
        static ComboBox Choices(IEnumerable<string> values,string current,bool editable=false) {
            var c=new ComboBox{ItemsSource=values.ToArray(),Padding=new Thickness(8,6,6,6),MinHeight=33,FontSize=14,IsEditable=editable};
            if(editable) {c.IsTextSearchEnabled=false;c.Text=current;} else c.SelectedItem=current;
            return c;
        }
        IEnumerable<string> Variables(int position) {
            return localVariables.Concat(document.Inputs.Select(p=>p.Name.Extent.Text)).Concat(steps.Take(position)
                .Where(s=>s.OutputName!=null).Select(s=>"$"+s.OutputName))
                .Concat(new[]{"$PSScriptRoot","$HOME"}).Distinct(StringComparer.OrdinalIgnoreCase);
        }
        bool Edit(Step s,int position,bool replace,Action<Step> insert=null) {
            if(s.Spec.IsCommand) return EditCommand(s,position,replace,insert);
            var form=new Form(this,(replace?"Edit ":"Add ")+s.Label,replace?"Update step":"Add step",s.Kind=="Script"?680:545);
            var panel=form.Fields;
            var readers=new List<Func<string>>();
            bool pick=false;
            Activity different=null;
            if(s.Spec.Desktop) {
                var top=new DockPanel{Margin=new Thickness(0,7,0,0)};
                var target=new Button{Content="Pick element",Margin=new Thickness(8,0,0,0)};
                DockPanel.SetDock(target,Dock.Right);top.Children.Add(target);
                var type=Choices(Library.All.Where(a=>a.Desktop).Select(a=>a.Label),s.Label);
                top.Children.Add(type);panel.Children.Add(top);
                type.SelectionChanged+=delegate {
                    different=Library.All.First(a=>a.Label==(string)type.SelectedItem);
                    form.Window.DialogResult=false;
                };
                target.Click+=delegate {pick=true;form.Window.DialogResult=false;};
            }
            if(s.Spec.Fields.Any(f=>"sf".Contains(f.Type))) form.Note("Choose a variable or enter plain text. Use $$ to start literal text with a dollar sign.");
            for(int i=0;i<s.Values.Length;i++) {
                var f=s.Spec.Fields[i];string value=s.Values[i];
                if(f.Type=='k') {
                    form.Caption(f.Label);
                    var mode=Choices(new[]{"Id","Name"},value);
                    panel.Children.Add(mode);readers.Add(()=>mode.Text);
                } else if("sfn".Contains(f.Type)) {
                    form.Caption(f.Label);
                    var suggestions=Variables(position);
                    if(s.Kind=="WebStart" && i==2) suggestions=new[]{"Chrome","Edge"}.Concat(suggestions);
                    if(s.Kind=="WebStart" && i==3) suggestions=new[]{"Visible","Headless"}.Concat(suggestions);
                    if(s.Kind=="XStyle" && i==3) suggestions=new[]{"Header","Bold","Currency","Percent","Date","Normal"}.Concat(suggestions);
                    var dock=new DockPanel();var input=Choices(suggestions,value,true);
                    if(f.Label=="CSS selector") {
                        var picker=new Button{Content="Pick on page",Margin=new Thickness(7,0,0,0)};
                        picker.Click+=async delegate {
                            picker.IsEnabled=false;
                            try {await PickWeb(form,input,position,s.Kind=="WebTable");}
                            catch(Exception ex) {if(form.Window.IsVisible) MessageBox.Show(form.Window,ex.Message,"Page picker");}
                            finally {picker.IsEnabled=true;}
                        };
                        DockPanel.SetDock(picker,Dock.Right);dock.Children.Add(picker);
                    }
                    if(f.Type=='f') {
                        var browse=new Button{Content="Browse",Margin=new Thickness(7,0,0,0)};
                        browse.Click+=delegate {
                            var d=new OpenFileDialog{CheckFileExists=false,Title="Choose file or type a new file name"};
                            if(s.Kind=="Child") {d.Filter="PowerShell workflow (*.ps1)|*.ps1";d.CheckFileExists=true;d.Title="Choose a workflow";}
                            if(d.ShowDialog(form.Window)==true) {
                                var path=d.FileName;
                                if(s.Kind=="Child" && file!=null && string.Equals(System.IO.Path.GetDirectoryName(file),System.IO.Path.GetDirectoryName(path),StringComparison.OrdinalIgnoreCase))
                                    path=System.IO.Path.GetFileName(path);
                                input.Text=Step.AsText(path);
                            }
                        };
                        DockPanel.SetDock(browse,Dock.Right);dock.Children.Add(browse);
                    }
                    dock.Children.Add(input);panel.Children.Add(dock);
                    readers.Add(()=>input.Text);
                } else {
                    string suffix=f.Type=='e'?"  ·  PowerShell expression":f.Type=='v'?"  ·  variable name":"";
                    var b=form.Input(f.Label+suffix,value,f.Type=='b'?(s.Kind=="Script"?280:100):0);
                    if(s.Kind=="Child" && i==2) {
                        var map=new Button{Content="Map inputs from script…",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,6,0,0)};
                        map.Click+=delegate {
                            try {MapInputs(form,readers[1](),b,position);}
                            catch(Exception ex) {MessageBox.Show(form.Window,ex.Message,"Map inputs");}
                        };
                        panel.Children.Add(map);
                    }
                    readers.Add(()=>Workflow.Normalize(b.Text));
                }
            }
            Action sync=delegate {for(int i=0;i<readers.Count;i++) s.Values[i]=readers[i]();};
            var preview=new TextBlock{Background=Color("#EFF4FA"),Padding=new Thickness(10),FontFamily=new FontFamily("Consolas"),
                Foreground=Color("#29456A"),Margin=new Thickness(0,12,0,0),TextWrapping=TextWrapping.Wrap,MaxHeight=110};
            if(s.Kind!="Script") {
                panel.Children.Add(preview);
                Action refresh=delegate {sync();preview.Text=s.Source;};
                panel.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler(delegate {refresh();}));
                panel.AddHandler(ComboBox.SelectionChangedEvent,new SelectionChangedEventHandler(delegate {form.Window.Dispatcher.BeginInvoke(refresh);}));
                form.Window.Loaded+=delegate {refresh();};
            }
            form.Accept=delegate {sync();s.Validate();return true;};
            if(!form.Show()) {
                if(pick || different!=null) {
                    sync();
                    if(different!=null) return Edit(new Step(different.Kind,s.Values.Take(3).ToArray()),position,replace,insert);
                    Pick(delegate(Step found) {
                        if(found==null) return;
                        Array.Copy(found.Values,s.Values,3);
                        if(s.Kind=="Select" && found.Kind=="Select") s.Values[3]=found.Values[3];
                        Edit(s,position,replace,insert);
                    },s.Kind);
                }
                return false;
            }
            if(insert!=null) {insert(s);return true;}
            Change(delegate {if(replace) steps[position]=s;else steps.Insert(position,s);});
            if(position>=steps.Count-1) Get<ScrollViewer>("Scroll").ScrollToEnd();
            return true;
        }

        static string ParamType(ParameterAst p) {
            var type=p.Attributes.OfType<TypeConstraintAst>().FirstOrDefault();
            return type==null?"object":type.TypeName.FullName;
        }
        static bool Required(ParameterAst p) {
            return p.Attributes.OfType<AttributeAst>().Any(a=>a.NamedArguments.Any(x=>
                x.ArgumentName.Equals("Mandatory",StringComparison.OrdinalIgnoreCase) &&
                (x.ExpressionOmitted || !x.Argument.Extent.Text.Equals("$false",StringComparison.OrdinalIgnoreCase))));
        }
        class InputRow {
            public TextBox Name,Default;
            public ComboBox Type;
            public CheckBox Mandatory;
            public string Source() {
                string name=Name.Text.Trim().TrimStart('$');
                if(!Regex.IsMatch(name,@"^[A-Za-z_]\w*\z")) throw new Exception("Enter a valid parameter name.");
                string type=Type.Text;
                string declaration=(Mandatory.IsChecked==true?"[Parameter(Mandatory)]":"")+"["+type+"]$"+name;
                if(Default.Text=="") return declaration;
                if(Mandatory.IsChecked==true || type=="switch") throw new Exception("Leave the default blank for required parameters and switches.");
                if(type=="int" || type=="double") {
                    if(!Regex.IsMatch(Default.Text,type=="int"?@"^-?\d+$":@"^-?\d+(\.\d+)?$")) throw new Exception("Enter a numeric default for "+name+".");
                    return declaration+" = "+Default.Text;
                }
                return declaration+" = "+Step.Literal(Default.Text);
            }
        }
        static readonly string[] types={"string","int","double","switch","datetime","string[]"};
        void EditInputs() {
            if(!Apply()) return;
            var form=new Form(this,"Script inputs","Apply inputs",685);
            form.Note("These become native PowerShell parameters. Assign a default or mark an input required. Use Write output to return values.");
            var rows=new List<InputRow>();
            var list=new StackPanel();form.Fields.Children.Add(list);
            Action<string,string,string,bool> add=delegate(string name,string type,string value,bool required) {
                var r=new InputRow{Name=Box(name),Type=Choices(types,type),Default=Box(value),Mandatory=new CheckBox{Content="Required",IsChecked=required,VerticalAlignment=VerticalAlignment.Center}};
                var line=new DockPanel{Margin=new Thickness(0,6,0,0)};
                r.Name.Width=149;r.Type.Width=104;r.Mandatory.Margin=new Thickness(10,0,6,0);
                r.Type.Margin=new Thickness(7,0,7,0);
                var rem=new Button{Content="×",Padding=new Thickness(8,4,8,4),ToolTip="Remove input"};
                rem.Click+=delegate {rows.Remove(r);list.Children.Remove(line);};
                DockPanel.SetDock(rem,Dock.Right);DockPanel.SetDock(r.Mandatory,Dock.Right);
                line.Children.Add(rem);line.Children.Add(r.Mandatory);line.Children.Add(r.Name);line.Children.Add(r.Type);line.Children.Add(r.Default);
                list.Children.Add(line);rows.Add(r);
            };
            form.Caption("Name                                      Type                      Default value");
            form.Fields.Children.Remove(list);form.Fields.Children.Add(list);
            bool complex=document.Parameters!=null && (document.Parameters.Attributes.Count>0 || document.Parameters.Extent.Text.Contains("#"));
            foreach(var p in document.Inputs) {
                string type=ParamType(p).ToLowerInvariant();
                var text=p.DefaultValue as StringConstantExpressionAst;
                if(!types.Contains(type) || p.Attributes.OfType<AttributeAst>().Any(a=>!a.Extent.Text.Equals("[Parameter(Mandatory)]",StringComparison.OrdinalIgnoreCase)) ||
                    (p.DefaultValue!=null && text==null && type!="int" && type!="double")) complex=true;
                add(p.Name.VariablePath.UserPath,type,p.DefaultValue==null?"":text==null?p.DefaultValue.Extent.Text:text.Value,Required(p));
            }
            if(complex) {
                code.Focus();code.Select(document.Parameters.Extent.StartOffset,document.Parameters.Extent.Text.Length);
                Status("Edit this advanced parameter block directly in PowerShell to preserve its attributes.");return;
            }
            if(rows.Count==0) add("Name","string","",false);
            var plus=new Button{Content="＋  Add input",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,12,0,0)};
            plus.Click+=delegate {add("","string","",false);}; form.Fields.Children.Add(plus);
            string next="";
            form.Accept=delegate {
                if(rows.Select(r=>r.Name.Text.Trim().TrimStart('$')).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Count)
                    throw new Exception("Each input needs a unique name.");
                string block=rows.Count==0?"":"param(\n    "+string.Join(",\n    ",rows.Select(r=>r.Source()))+"\n)";
                var p=document.Parameters;
                next=p==null ? block+(block.Length==0?"":"\n\n")+Body :
                    Body.Substring(0,p.Extent.StartOffset)+block+Body.Substring(p.Extent.EndOffset);
                Workflow.Syntax(next);return true;
            };
            if(form.Show()) UpdateSource(next);
        }
    }
}
