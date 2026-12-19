using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ShellFlow {
    static class ModuleCatalog {
        public static string DataRoot=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static string DirectoryPath {get{return Path.Combine(DataRoot,Workflow.Product);}}
        static string FileName {get{return Path.Combine(DirectoryPath,"catalog.txt");}}
        public static string Cache {
            get {
                try {
                    if(File.Exists(FileName)) return File.ReadAllText(FileName);
                    string previous=Path.Combine(DataRoot,Workflow.LegacyProduct,"catalog.txt");
                    if(!File.Exists(previous)) return "";
                    string text=File.ReadAllText(previous);
                    try {
                        Directory.CreateDirectory(DirectoryPath);
                        File.Copy(previous,FileName,false);
                    } catch(IOException) {} catch(UnauthorizedAccessException) {}
                    return text;
                }
                catch(IOException) {return "";}
                catch(UnauthorizedAccessException) {return "";}
            }
        }
        public static string[] Selection {
            get {return Workflow.Normalize(Cache).Split('\n').Where(s=>s.StartsWith("# ")).Select(s=>s.Substring(2)).ToArray();}
        }
        public static void Save(string[] paths,string metadata) {
            Directory.CreateDirectory(DirectoryPath);
            string tmp=Path.Combine(DirectoryPath,Guid.NewGuid()+".tmp");
            try {
                File.WriteAllText(tmp,string.Join("\n",paths.Select(p=>"# "+p))+"\n"+metadata,new UTF8Encoding(true));
                if(File.Exists(FileName)) File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
            } finally {if(File.Exists(tmp)) File.Delete(tmp);}
        }
        public static async Task<string> Discover(string[] paths=null,string testRoot=null) {
            if(paths!=null && paths.Length==0) return "";
            var prefix=Path.Combine(Path.GetTempPath(),"ShellFlow-catalog-"+Guid.NewGuid().ToString("N"));
            string script=prefix+".ps1",selection=prefix+".txt",data=prefix+".out";
            try {
                File.WriteAllText(script,Workflow.Resource("Discover.ps1"),new UTF8Encoding(true));
                var info=new ProcessStartInfo {
                    FileName=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments="-NoProfile -NonInteractive -File \""+script+"\"",
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true
                };
                info.EnvironmentVariables["SHELLFLOW_CATALOG"]=data;
                info.EnvironmentVariables.Remove("SHELLFLOW_SELECTION");
                if(testRoot!=null) info.EnvironmentVariables["PSModulePath"]=testRoot+";"+Environment.GetEnvironmentVariable("PSModulePath");
                if(paths!=null) {
                    File.WriteAllLines(selection,paths,new UTF8Encoding(true));
                    info.EnvironmentVariables["SHELLFLOW_SELECTION"]=selection;
                }
                using(var child=Process.Start(info)) {
                    var errors=child.StandardError.ReadToEndAsync();
                    var output=child.StandardOutput.ReadToEndAsync();
                    if(!await Task.Run(()=>child.WaitForExit(90000))) {
                        child.Kill();throw new Exception("The module scan timed out. Choose fewer modules and try again.");
                    }
                    await output;
                    var message=await errors;
                    if(child.ExitCode!=0) throw new Exception(message.Length>1600?message.Substring(0,1600):message);
                    return File.Exists(data)?Workflow.Normalize(File.ReadAllText(data)):"";
                }
            } finally {foreach(string f in new[]{script,selection,data}) if(File.Exists(f)) File.Delete(f);}
        }
    }

    partial class Studio {
        void ManageModules() {
            if(!Apply()) return;
            var form=new Form(this,"PowerShell modules","Apply selection",710);
            form.Note("Choose trusted modules to add to Commands. Applying imports each selected module in a separate PowerShell process and saves the command list for this Windows account. The built-in catalog stays available.");
            form.Caption("Find an installed module");
            var actions=new DockPanel{Margin=new Thickness(0,9,0,8)};
            var refresh=new Button{Content="Refresh",Margin=new Thickness(8,0,0,0)};
            DockPanel.SetDock(refresh,Dock.Right);actions.Children.Add(refresh);
            var filter=Box("");filter.ToolTip="Filter by module name";
            actions.Children.Add(filter);form.Fields.Children.Add(actions);
            var summary=Label("",13,"#5C6D89",true);form.Fields.Children.Add(summary);
            var panel=new StackPanel();
            form.Fields.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Height=Math.Min(390,SystemParameters.WorkArea.Height*.42),Margin=new Thickness(0,8,0,0)});
            var checkedPaths=new HashSet<string>(ModuleCatalog.Selection,StringComparer.OrdinalIgnoreCase);
            var modules=new List<string[]>();
            bool busy=false,closed=false,confirmed=false,loaded=false;
            Action update=delegate {
                summary.Text=modules.Count+" installed    ·    "+checkedPaths.Count+" selected    ·    "+Library.Cmdlets.Count+" commands currently available";
            };
            Action draw=delegate {
                panel.Children.Clear();
                foreach(var m in modules.Where(m=>m[0].IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)>=0)) {
                    var line=new DockPanel{Margin=new Thickness(3,6,8,6),ToolTip=m[2]};
                    var check=new CheckBox{Content=m[0],IsChecked=checkedPaths.Contains(m[2]),VerticalAlignment=VerticalAlignment.Center,
                        FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Color("#263B57")};
                    check.Click+=delegate {if(check.IsChecked==true) checkedPaths.Add(m[2]);else checkedPaths.Remove(m[2]);update();};
                    var count=Label(m[3]+" exports",12,"#61748E");count.Width=98;
                    var version=Label(m[1],12,"#61748E");version.Width=116;
                    DockPanel.SetDock(count,Dock.Right);DockPanel.SetDock(version,Dock.Right);
                    line.Children.Add(count);line.Children.Add(version);line.Children.Add(check);panel.Children.Add(line);
                }
                update();
            };
            Action<bool> lockForm=value=>{busy=value;refresh.IsEnabled=filter.IsEnabled=panel.IsEnabled=form.Submit.IsEnabled=!value;};
            Func<Task> scan=async delegate {
                lockForm(true);summary.Text="Finding installed Windows PowerShell modules…";
                try {
                    var text=await ModuleCatalog.Discover();
                    if(closed) return;
                    modules=text.Split('\n').Select(line=>line.Split('|')).Where(m=>m.Length==4).ToList();
                    checkedPaths.IntersectWith(modules.Select(m=>m[2]));loaded=true;draw();
                } catch(Exception ex) {if(!closed) MessageBox.Show(form.Window,ex.Message,"Module scan failed");}
                finally {lockForm(false);form.Submit.IsEnabled=loaded;}
            };
            form.Window.Loaded+=async delegate {await scan();};
            form.Window.Closed+=delegate {closed=true;};
            filter.TextChanged+=delegate {if(!busy) draw();};
            refresh.Click+=async delegate {await scan();};
            form.Accept=delegate {return confirmed;};
            form.Submit.Click+=async delegate {
                if(busy || confirmed) return;
                lockForm(true);summary.Text="Reading command parameters…";
                try {
                    var paths=checkedPaths.ToArray();
                    var text=await ModuleCatalog.Discover(paths);
                    if(closed) return;
                    ModuleCatalog.Save(paths,text);
                    CmdCall.Reload(text); Library.RefreshCommands();
                    Render(Workflow.Parse(Body));SetLibrary(true);
                    Status("Module catalog updated. "+Library.Cmdlets.Count+" commands available.");
                    confirmed=true;form.Window.DialogResult=true;
                } catch(Exception ex) {if(!closed) MessageBox.Show(form.Window,ex.Message,"Could not update command catalog");}
                finally {lockForm(false);update();}
            };
            form.Show();
        }
    }
}
