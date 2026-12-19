using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Management.Automation.Language;
using System.Windows;
using System.Windows.Controls;

namespace ShellFlow {
    class CmdParameter {
        public string Name,Type;
        public string[] Suggestions;
        public bool Mandatory;
        public bool Switch {get{return Type=="SwitchParameter";}}
        public CmdParameter(string entry) {
            var parts=entry.Split(':');Name=parts[0];Type=parts[1];Mandatory=parts[2]=="1";
            Suggestions=parts[3].Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries);
        }
    }
    class CmdSet {
        public string Name;
        public CmdParameter[] Fields;
    }
    // Use only named parameters for visual editing. Keep pipelines and other input as code.
    class CmdCall {
        public string Result="";
        public CmdSet Set;
        public Dictionary<string,string> Arguments=new Dictionary<string,string>();
        public static Dictionary<string,List<CmdSet>> Commands=new Dictionary<string,List<CmdSet>>();
        public static Dictionary<string,string> Modules=new Dictionary<string,string>();
        public static Dictionary<string,string> Kinds=new Dictionary<string,string>();
        static CmdCall() { Reload(ModuleCatalog.Cache); }
        public static void Reload(string extra) {
            Commands.Clear();Modules.Clear();Kinds.Clear();
            Read(Workflow.Resource("Commands.txt"),false);
            Read(extra,true);
        }
        static void Read(string text,bool dynamicModule) {
            foreach(var line in Workflow.Normalize(text).Split('\n')) {
                if(line.Length==0) continue;
                var parts=line.Split('|');
                if(parts.Length!=5 || !Regex.IsMatch(parts[0],@"^[a-zA-Z][a-zA-Z0-9]*-[a-zA-Z][a-zA-Z0-9]*$") ||
                   !Regex.IsMatch(parts[3],@"^[a-zA-Z0-9_.-]+$")) continue;
                if(dynamicModule) {
                    if(Modules.ContainsKey(parts[0]) && Modules[parts[0]]==parts[3]) continue;
                    parts[0]=parts[3]+"\\"+parts[0];
                }
                if(parts[2].Length>0 && parts[2].Split(',').Any(f=>f.Split(':').Length!=4 || !Regex.IsMatch(f,@"^[a-zA-Z_]\w*:"))) continue;
                Modules[parts[0]]=parts[3];
                Kinds[parts[0]]=parts[4];
                if(!Commands.ContainsKey(parts[0])) Commands.Add(parts[0],new List<CmdSet>());
                Commands[parts[0]].Add(new CmdSet{Name=parts[1],Fields=parts[2].Split(',').Where(s=>s.Length>0)
                    .Select(s=>new CmdParameter(s)).ToArray()});
            }
        }
        public string Source(string command) {
            var result=(Result==""?"":"$"+Result+" = ")+command;
            foreach(var field in Set.Fields) {
                string value;
                if(!Arguments.TryGetValue(field.Name,out value) || value=="") continue;
                result+=" -"+field.Name;
                if(field.Switch) continue;
                if(value.StartsWith("=") && !value.StartsWith("==")) result+=" ("+value.Substring(1)+")";
                else if(Regex.IsMatch(value,@"^\$[A-Za-z_]\w*\z")) result+=" "+value;
                else result+=" "+Step.Literal(value.StartsWith("$$") || value.StartsWith("==")?value.Substring(1):value);
            }
            return result;
        }
        public static CmdCall Decode(string raw,out string name) {
            name=null;
            if(!Regex.IsMatch(raw,@"^(?:\$[A-Za-z_]\w* = )?(?:[a-zA-Z0-9_.-]+\\)?[A-Za-z][a-zA-Z0-9]*-[A-Za-z]")) return null;
            var tree=Workflow.Syntax(raw);
            if(tree.EndBlock==null || tree.EndBlock.Statements.Count!=1) return null;
            StatementAst st=tree.EndBlock.Statements[0];
            var call=new CmdCall();
            var assignment=st as AssignmentStatementAst;
            if(assignment!=null) {call.Result=assignment.Left.Extent.Text.TrimStart('$');st=assignment.Right;}
            var pipe=st as PipelineAst;
            if(pipe==null || pipe.PipelineElements.Count!=1) return null;
            var cmd=pipe.PipelineElements[0] as CommandAst;
            if(cmd==null || cmd.GetCommandName()==null || !Commands.ContainsKey(cmd.GetCommandName())) return null;
            name=cmd.GetCommandName();
            var parts=cmd.CommandElements;
            foreach(var set in Commands[name]) {
                call.Set=set;call.Arguments.Clear();
                bool valid=true;
                for(int i=1;i<parts.Count;i++) {
                    var p=parts[i] as CommandParameterAst;
                    if(p==null) {valid=false;break;}
                    var field=set.Fields.FirstOrDefault(f=>f.Name==p.ParameterName);
                    if(field==null) {valid=false;break;}
                    string value="true";
                    if(!field.Switch) {
                        if(++i==parts.Count) {valid=false;break;}
                        var arg=parts[i];var text=arg as StringConstantExpressionAst;
                        if(text!=null) value=text.Value.StartsWith("=")?"="+text.Value:Step.AsText(text.Value);
                        else if(arg is VariableExpressionAst) value=arg.Extent.Text;
                        else if(arg is ParenExpressionAst) value="="+arg.Extent.Text.Substring(1,arg.Extent.Text.Length-2);
                        else {valid=false;break;}
                    }
                    call.Arguments[p.ParameterName]=value;
                }
                if(valid && call.Source(name)==raw) return call;
            }
            return null;
        }
    }
    partial class Studio {
        bool EditCommand(Step step,int position,bool replace,Action<Step> insert) {
            string command=step.Kind,unused;
            var call=CmdCall.Decode(step.Source,out unused)??new CmdCall{Set=CmdCall.Commands[command][0]};
            var form=new Form(this,step.Label,replace?"Update command":"Add command",640);
            form.Note("Leave optional parameters blank. Enter text, $variable or =expression. Use $$ or == for a literal prefix. Review the command before running.");
            form.Caption(CmdCall.Modules[command]+"   /   "+CmdCall.Kinds[command]+"   /   Parameter set");
            var combo=Choices(CmdCall.Commands[command].Select(s=>s.Name),call.Set.Name);
            form.Fields.Children.Add(combo);
            var result=form.Input("Store in variable   ·   leave blank to send to output",call.Result);
            var fields=new StackPanel();
            var preview=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Color("#36517A"),FontFamily=new System.Windows.Media.FontFamily("Consolas"),
                Background=Color("#F1F4FA"),Padding=new Thickness(9),Margin=new Thickness(0,10,0,6)};
            form.Fields.Children.Add(preview);form.Fields.Children.Add(fields);
            Action update=delegate {
                call.Result=result.Text.Trim().TrimStart('$');
                preview.Text=call.Source(command);
            };
            Action render=delegate {
                fields.Children.Clear();
                foreach(var p in call.Set.Fields.OrderByDescending(p=>p.Mandatory)) {
                    var line=new DockPanel{Margin=new Thickness(0,5,0,0)};
                    string value;call.Arguments.TryGetValue(p.Name,out value);
                    var label=Label((p.Mandatory?"* ":"")+p.Name,13,"#384968",true);
                    label.Width=209;label.ToolTip=p.Name+"  ·  "+p.Type;line.Children.Add(label);
                    if(p.Switch) {
                        var toggle=new CheckBox{Content="Enable",IsChecked=!string.IsNullOrEmpty(value),VerticalAlignment=VerticalAlignment.Center,Height=29};
                        toggle.Click+=delegate {call.Arguments[p.Name]=toggle.IsChecked==true?"true":"";update();};
                        line.Children.Add(toggle);
                    } else {
                        var type=Label(p.Type,11,"#6B7892");type.Width=110;type.ToolTip=p.Type;DockPanel.SetDock(type,Dock.Right);line.Children.Add(type);
                        var options=p.Suggestions.Concat(Variables(position)).Distinct(StringComparer.OrdinalIgnoreCase);
                        var input=Choices(options,value??"",true);
                        input.IsTextSearchEnabled=false;input.Margin=new Thickness(0,0,8,0);
                        input.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler(delegate(object sender,TextChangedEventArgs e) {
                            var editor=e.OriginalSource as TextBox;
                            if(editor!=null) {call.Arguments[p.Name]=editor.Text;update();}
                        }));
                        input.SelectionChanged+=delegate {
                            if(input.SelectedItem!=null) {call.Arguments[p.Name]=(string)input.SelectedItem;update();}
                        };
                        line.Children.Add(input);
                    }
                    fields.Children.Add(line);
                }
                update();
            };
            combo.SelectionChanged+=delegate {
                call.Set=CmdCall.Commands[command][combo.SelectedIndex];
                call.Arguments.Clear();render();
            };
            result.TextChanged+=delegate {update();};
            render();
            form.Accept=delegate {
                if(call.Result!="" && !Regex.IsMatch(call.Result,@"^[A-Za-z_]\w*\z")) throw new Exception("Enter a variable name such as result.");
                foreach(var f in call.Set.Fields.Where(f=>f.Mandatory)) {
                    if(!call.Arguments.ContainsKey(f.Name) || call.Arguments[f.Name]=="") throw new Exception("Supply "+f.Name+".");
                }
                step.Values[0]=call.Source(command);step.Validate();return true;
            };
            if(!form.Show()) return false;
            if(insert!=null) {insert(step);return true;}
            Change(delegate {if(replace) steps[position]=step;else steps.Insert(position,step);});
            if(position>=steps.Count-1) Get<ScrollViewer>("Scroll").ScrollToEnd();
            return true;
        }
    }
}
