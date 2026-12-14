using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;

namespace FlowShell {
    partial class Studio {
        Process child;
        bool stopped;
        async void RunOrStop() {
            if (running) {
                try { if (child != null && !child.HasExited) { stopped=true; child.Kill(); } }
                catch(Exception ex) { Error(ex.Message); }
                return;
            }
            if (recording || picking || !Apply() || string.IsNullOrWhiteSpace(Body)) return;
            stopped=false; running=true;
            string directory=file == null ? AppDomain.CurrentDomain.BaseDirectory : Path.GetDirectoryName(file);
            string script=Path.Combine(file==null ? Path.GetTempPath() : directory,"FlowShell-"+Guid.NewGuid().ToString("N")+".ps1");
            try {
                // The file is a snapshot of the live editor. Saved workflows keep their script directory.
                File.WriteAllText(script, Workflow.Wrap(Body), new UTF8Encoding(true));
                Txt("RunText").Text="Stop"; Txt("RunIcon").Text="\uE71A";
                output.Text="Running…"; output.Foreground=Color("#C5F5DA");
                ShowCode(false); Status("Running " + display);
                var options=new ProcessStartInfo {
                    FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments="-NoLogo -NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); & $env:FLOWSHELL_SCRIPT\"",
                    CreateNoWindow=true, UseShellExecute=false, WorkingDirectory=directory,
                    RedirectStandardOutput=true, RedirectStandardError=true, StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8
                };
                options.EnvironmentVariables["FLOWSHELL_SCRIPT"]=script;
                options.EnvironmentVariables["FLOWSHELL_STUDIO_PID"]=Process.GetCurrentProcess().Id.ToString();
                child=Process.Start(options);
                var stdout=child.StandardOutput.ReadToEndAsync();
                var stderr=child.StandardError.ReadToEndAsync();
                await Task.Run(delegate { child.WaitForExit(); });
                string text=(await stdout).TrimEnd();
                string err=(await stderr).TrimEnd();
                bool ok=child.ExitCode==0 && !stopped;
                output.Text=stopped?"Stopped.":(text + (err.Length>0 ? "\r\n"+err : "")).Trim('\r','\n');
                if (output.Text.Length==0) output.Text=ok?"Completed without pipeline output.":"PowerShell exited with code " + child.ExitCode;
                if (!ok) output.Foreground=Color("#FFAFAF");
                output.ScrollToHome();
                Status(stopped?"Stopped.":ok?"Completed   /   "+steps.Count+" steps in this workflow.":"PowerShell reported an error. See Output.", !ok);
            } catch(Exception ex) { output.Text=ex.Message; Status(ex.Message,true); }
            finally {
                if (child!=null) { child.Dispose(); child=null; }
                try { if (File.Exists(script)) File.Delete(script); }
                catch(Exception ex) { Status("Could not remove temporary script: "+ex.Message,true); }
                running=false; Txt("RunText").Text="Run workflow"; Txt("RunIcon").Text="\uE768"; Refresh();
            }
        }
    }
}
