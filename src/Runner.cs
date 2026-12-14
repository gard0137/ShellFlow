using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Management.Automation;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace FlowShell {
    partial class Studio {
        Process child;
        bool stopped;
        class Arguments {
            public Hashtable Values=new Hashtable(StringComparer.OrdinalIgnoreCase);
            public string[] Lines=new string[0];
        }
        Arguments Ask(bool pipeline) {
            var args=new Arguments();
            if(!pipeline && !document.Inputs.Any() && Body.IndexOf("$input",StringComparison.OrdinalIgnoreCase)<0) return args;
            var form=new Form(this,"Run workflow","Run");
            form.Note("Blank fields use the script defaults. Values apply to this run only.");
            var reads=new List<Action>();
            foreach(var p in document.Inputs) {
                var name=p.Name.VariablePath.UserPath;
                var type=ParamType(p);
                bool required=Required(p);
                var title=name+"   ·   "+type+(required?"   ·   required":"")+(p.DefaultValue!=null?"   ·   default "+p.DefaultValue.Extent.Text:"");
                if(type.Equals("switch",StringComparison.OrdinalIgnoreCase) || type.Equals("bool",StringComparison.OrdinalIgnoreCase)) {
                    form.Caption(title);var choice=Choices(new[]{"Default","True","False"},"Default");form.Fields.Children.Add(choice);
                    reads.Add(delegate {
                        if(choice.Text!="Default") args.Values[name]=choice.Text=="True";
                        else if(required) throw new Exception("Choose a value for "+name+".");
                    });
                } else {
                    bool array=type.EndsWith("[]");
                    var input=form.Input(title+(array?"  (one per line)":""),"",array?76:0);
                    reads.Add(delegate {
                        if(input.Text.Length>0) args.Values[name]=array?(object)Workflow.Normalize(input.Text).Split('\n'):input.Text;
                        else if(required) throw new Exception("Supply a value for "+name+".");
                    });
                }
            }
            var lines=form.Input("Pipeline input   ·   optional, one item per line","",80);
            form.Accept=delegate {
                args.Values.Clear();foreach(var read in reads) read();
                if(lines.Text.Length>0) args.Lines=Workflow.Normalize(lines.Text).Split('\n');
                return true;
            };
            return form.Show()?args:null;
        }
        async void RunOrStop(bool pipeline=false) {
            if(running) {
                try {if(child!=null && !child.HasExited) {stopped=true;child.Kill();}}
                catch(Exception ex) {Error(ex.Message);}
                return;
            }
            if(picking || !Apply() || string.IsNullOrWhiteSpace(Body)) return;
            var args=Ask(pipeline);
            if(args!=null) await Run(args);
        }
        // Pass values over standard input as serialized data, never as fragments of PowerShell code.
        const string Launcher=@"
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$data = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::In.ReadToEnd()))
$run = [Management.Automation.PSSerializer]::Deserialize($data)
$bound = $run.ValuesMap
if ($run.Lines.Count) { $run.Lines | & $env:FLOWSHELL_SCRIPT @bound }
else { & $env:FLOWSHELL_SCRIPT @bound }
";
        async Task ReadStream(StreamReader reader,bool error) {
            var buffer=new char[4096];
            int n;
            while((n=await reader.ReadAsync(buffer,0,buffer.Length))>0) {
                if(error) output.Foreground=Color("#FFBEB6");
                if(output.Text.Length>500000) output.Text=output.Text.Substring(100000);
                output.AppendText(new string(buffer,0,n));
                output.ScrollToEnd();
            }
        }
        async Task<bool> Run(Arguments args) {
            if(running) return false;
            stopped=false;running=true;
            string dir=file==null?AppDomain.CurrentDomain.BaseDirectory:Path.GetDirectoryName(file);
            string script=Path.Combine(file==null?Path.GetTempPath():dir,"FlowShell-"+Guid.NewGuid().ToString("N")+".ps1");
            var clock=Stopwatch.StartNew();
            try {
                File.WriteAllText(script,Workflow.Wrap(Body),new UTF8Encoding(true));
                Txt("RunText").Text="Stop";Txt("RunIcon").Text="\uE71A";Txt("Result").Text="Running…";
                output.Clear();output.Foreground=Color("#C6F1DF");Refresh();Status("Running "+display);
                var options=new ProcessStartInfo {
                    FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments="-NoLogo -NoProfile -NonInteractive -Command \""+Launcher.Replace("\r","").Trim().Replace("\nelse"," else").Replace("\n","; ")+"\"",
                    CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=dir,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                };
                options.EnvironmentVariables["FLOWSHELL_SCRIPT"]=script;
                var data=new Hashtable{{"ValuesMap",args.Values},{"Lines",args.Lines}};
                string payload=Convert.ToBase64String(Encoding.UTF8.GetBytes(PSSerializer.Serialize(data,5)));
                child=Process.Start(options);
                var stdout=ReadStream(child.StandardOutput,false);
                var stderr=ReadStream(child.StandardError,true);
                try {await child.StandardInput.WriteAsync(payload);child.StandardInput.Close();}
                catch(IOException) { if (!child.HasExited && !stopped) throw; }
                await Task.WhenAll(stdout,stderr,Task.Run(delegate {child.WaitForExit();}));
                bool ok=!stopped && child.ExitCode==0;
                var result=stopped?"Stopped":ok?"Completed":"Failed";
                Txt("Result").Text=result+"   ·   "+clock.Elapsed.TotalSeconds.ToString("0.0")+" s";
                if(output.Text.Length==0) output.Text=ok?"Completed without pipeline output.":result;
                Status(result+"   /   "+display,!ok);
                return ok;
            } catch(Exception ex) {output.AppendText(testing?ex.ToString():ex.Message);Txt("Result").Text="Failed";Status(ex.Message,true);return false;}
            finally {
                if(child!=null) {child.Dispose();child=null;}
                try {if(File.Exists(script)) File.Delete(script);}
                catch(Exception ex) {Status("Could not remove temporary script: "+ex.Message,true);}
                running=false;Txt("RunText").Text="Run workflow";Txt("RunIcon").Text="\uE768";Refresh();
            }
        }
    }
}
