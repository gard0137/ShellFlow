using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Management.Automation.Language;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ShellFlow {
    partial class Studio {
        string LocalPath(string value) {
            if(string.IsNullOrWhiteSpace(value) || value.StartsWith("$")) throw new Exception("Choose a file path to read its parameters.");
            if(Path.IsPathRooted(value)) return value;
            if(file==null) throw new Exception("Save the parent workflow before using a relative path.");
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file),value));
        }
        // Only inspect syntax. Never run the child to discover its inputs.
        static Dictionary<string,string> ReadMap(string text) {
            var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(string.IsNullOrWhiteSpace(text)) return map;
            var table=Workflow.Syntax(text).Find(a=>a is HashtableAst,true) as HashtableAst;
            const string message="The input mapper needs a literal hashtable with named keys. You can edit the expression directly.";
            if(table==null || table.Extent.Text!=text.Trim()) throw new Exception(message);
            foreach(var pair in table.KeyValuePairs) {
                var key=pair.Item1 as StringConstantExpressionAst;
                if(key==null) throw new Exception(message);
                string raw=pair.Item2.Extent.Text;
                if(Regex.IsMatch(raw,@"^'(?:[^']|'')+'$")) {
                    raw=Step.AsText(raw.Substring(1,raw.Length-2).Replace("''","'"));
                    if(raw.StartsWith("=")) raw="="+raw;
                } else if(!Regex.IsMatch(raw,@"^\$[a-zA-Z_]\w*$")) raw="="+raw;
                map.Add(key.Value,raw);
            }
            return map;
        }
        static string MapValue(string text) {
            if(text.StartsWith("=") && !text.StartsWith("==")) {
                var expr=text.Substring(1);
                Workflow.Syntax("$value = ("+expr+")");
                return expr;
            }
            return Regex.IsMatch(text,@"^\$[A-Za-z_]\w*$")?text:Step.Literal(text.StartsWith("==")||text.StartsWith("$$")?text.Substring(1):text);
        }
        void MapInputs(Form parent,string path,TextBox arguments,int position) {
            var script=LocalPath(path);
            var parameters=Workflow.Syntax(File.ReadAllText(script)).ParamBlock;
            if(parameters==null || parameters.Parameters.Count==0) throw new Exception("No declared parameters. You can still supply pipeline input.");
            var existing=ReadMap(arguments.Text);
            var form=new Form(this,"Inputs for "+Path.GetFileName(script),"Use inputs",580);
            form.Window.Owner=parent.Window;
            form.Note("Choose a variable, type text or use =expression. Blank fields use defaults. Use $$ or == for a literal prefix.");
            var bindings=new List<Func<string>>();
            foreach(var p in parameters.Parameters) {
                string name=p.Name.VariablePath.UserPath, type=ParamType(p);
                if(!Regex.IsMatch(name,@"^[a-zA-Z_]\w*$")) throw new Exception("Use the Arguments expression for special parameter names.");
                string current;existing.TryGetValue(name,out current);
                existing.Remove(name);
                bool required=Required(p);
                form.Caption(name+"   ·   "+type+(required?"   ·   required":"")+(p.DefaultValue==null?"":"   ·   default "+p.DefaultValue.Extent.Text));
                var options=Variables(position);
                if(Regex.IsMatch(type,@"^(switch|bool)$",RegexOptions.IgnoreCase)) options=new[]{"$true","$false"}.Concat(options);
                var box=Choices(options,current??"",true);
                form.Fields.Children.Add(box);
                bindings.Add(delegate {
                    if(box.Text.Length==0 && required) throw new Exception("Supply a value for "+name+".");
                    return box.Text.Length==0?null:name+" = "+MapValue(box.Text);
                });
            }
            if(existing.Count>0) throw new Exception("The script does not declare "+string.Join(", ",existing.Keys)+". Review Arguments first.");
            form.Accept=delegate {
                var result="@{ "+string.Join("; ",bindings.Select(b=>b()).Where(v=>v!=null))+" }";
                Workflow.Syntax(result);
                arguments.Text=result;
                return true;
            };
            form.Show();
        }

        async Task PickWeb(Form parent,ComboBox target,int position,bool table) {
            var previous=steps.Take(position).Reverse().FirstOrDefault(s=>s.Kind=="WebStart" || s.Kind=="WebGo" || s.Kind=="WebTab");
            string url=previous!=null && !previous.Values[1].StartsWith("$")?previous.Values[1]:"";
            var form=new Form(this,"Pick on page","Open page");
            form.Window.Owner=parent.Window;
            form.Note("Open a fresh browser profile. Shift + click "+(table?"a table":"an element")+" to use its CSS selector. Esc cancels. The picker closes after two minutes.");
            var location=form.Input("URL or local HTML file",url);
            form.Caption("Browser");
            var engine=Choices(new[]{"Chrome","Edge"},previous!=null && previous.Kind=="WebStart" && previous.Values[2]=="Edge"?"Edge":"Chrome");
            form.Fields.Children.Add(engine);
            form.Accept=delegate {
                url=location.Text.Trim();
                if(!Regex.IsMatch(url,@"^(https?://|file:)",RegexOptions.IgnoreCase)) url=LocalPath(url);
                return true;
            };
            if(!form.Show()) return;
            string prefix=Path.Combine(Path.GetTempPath(),"ShellFlow-pick-"+Guid.NewGuid().ToString("N"));
            string script=prefix+".ps1", result=prefix+".txt";
            try {
                File.WriteAllText(script,Workflow.Resource("Browser.ps1")+"\n"+Workflow.Resource("PickWeb.ps1"),new UTF8Encoding(true));
                var start=new ProcessStartInfo {
                    FileName=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments="-NoProfile -NonInteractive -File \""+script+"\"",
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true
                };
                start.EnvironmentVariables["SHELLFLOW_PICK_URL"]=url;
                start.EnvironmentVariables["SHELLFLOW_PICK_ENGINE"]=engine.Text;
                start.EnvironmentVariables["SHELLFLOW_PICK_TABLE"]=table?"1":"0";
                start.EnvironmentVariables["SHELLFLOW_PICK_RESULT"]=result;
                using(var child=Process.Start(start)) {
                    var errors=await child.StandardError.ReadToEndAsync();
                    await Task.Run(()=>child.WaitForExit());
                    if(child.ExitCode!=0) throw new Exception(errors);
                    var selector=File.ReadAllText(result);
                    if(selector.Length>0) target.Text=Step.AsText(selector);
                }
            } finally {
                if(File.Exists(script)) File.Delete(script);
                if(File.Exists(result)) File.Delete(result);
            }
        }
    }
}
