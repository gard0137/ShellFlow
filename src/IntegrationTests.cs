using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace ShellFlow {
    partial class Studio {
        async Task TestIntegrations(string dir,Action<string> log) {
            string samples=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\examples"));
            dir=Path.GetFullPath(dir);
            var root=Path.Combine(dir,"Sample modules");
            var module=Path.Combine(root,@"FlowSample\FlowSample.psm1");
            Directory.CreateDirectory(Path.GetDirectoryName(module));
            File.WriteAllText(module,@"function Get-SampleLabel {
    param([Parameter(Mandatory)][string]$Name,[ValidateSet('Blue','Green')]$Color='Blue')
    Write-Output ($Name+' '+$Color)
}");
            var listing=await ModuleCatalog.Discover(null,root);
            Check(listing.Contains("FlowSample|"),"Find installed sample module");
            var metadata=await ModuleCatalog.Discover(new[]{module},root);
            var count=Library.Cmdlets.Count;
            string previous=Environment.GetEnvironmentVariable("PSModulePath");
            try {
                ModuleCatalog.Save(new[]{module},metadata);
                CmdCall.Reload(ModuleCatalog.Cache);
                Library.RefreshCommands();SetLibrary(true);
                const string cmd=@"FlowSample\Get-SampleLabel";
                Check(ModuleCatalog.Selection.Single()==module && Library.Cmdlets.Count==count+1 && CmdCall.Commands.ContainsKey(cmd),"Discover command: "+metadata);
                var fields=CmdCall.Commands[cmd].First().Fields;
                Check(fields.Length==2 && fields.First(f=>f.Name=="Name").Mandatory && fields.First(f=>f.Name=="Color").Suggestions.Contains("Blue"),"Metadata: "+metadata);
                Environment.SetEnvironmentVariable("PSModulePath",root+";"+previous);
                Load(@"$label = FlowSample\Get-SampleLabel -Name 'Mia' -Color 'Green'"+"\nWrite-Output -InputObject $label",null,"Module.ps1");
                Check(steps[0].Kind==cmd,"Reopen module command");
                var dialog=AcceptDialog();Edit(steps[0].Copy(),0,true);await dialog;
                Check(await Run(new Arguments()) && output.Text.Trim()=="Mia Green","Module run: "+output.Text);
            } finally {
                Environment.SetEnvironmentVariable("PSModulePath",previous);
                ModuleCatalog.Save(new string[0],"");CmdCall.Reload("");Library.RefreshCommands();SetLibrary(false);
            }
            Check(Library.Cmdlets.Count==count,"Remove module");
            log("Module scan, opt-in import, parameter suggestions, cache, command form and execution passed");

            string parent=Path.Combine(dir,"Parent.ps1");
            var child=Path.Combine(dir,"Child.ps1");
            File.WriteAllText(child,"param([string]$Prefix,[switch]$Caps)\nforeach ($s in $input) {if ($Caps) { $s=$s.ToUpper() }; $Prefix+$s }");
            var map=ReadMap("@{ Prefix = 'it''s '; Caps = $true }");
            Check(MapValue(map["Prefix"])=="'it''s '" && MapValue(map["Caps"])=="$true","Input mapping");
            var call=new Step("Child","results","Child.ps1","@{ Prefix = 'it''s '; Caps = $true }","@('ab','cd')");
            Load(call.Source+"\nWrite-Output -InputObject $results",parent,"Parent.ps1");
            Check(steps[0].Kind=="Child" && await Run(new Arguments()) && output.Text.Replace("\r","").Trim()=="it's AB\nit's CD","Child results: "+output.Text);
            File.WriteAllText(child,Workflow.Wrap(new Step("Child","value","Child.ps1").Source));
            Load(new Step("Child","value","Child.ps1").Source,parent,"Parent.ps1");
            Check(!await Run(new Arguments()) && output.Text.Contains("Recursive workflow"),"Recursion check: "+output.Text);
            log("Reusable workflows, relative paths, switch, pipeline, output and recursion guard passed");

            var workbook=Path.Combine(dir,"Editing-"+Guid.NewGuid().ToString("N")+".xlsx");
            Load("$book = "+Step.Literal(workbook)+"\n"+@"$rows = @([pscustomobject]@{A='Item'; B=2})
Write-FlowWorkbook -Path $book -Sheet 'Original' -Rows $rows
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Append -Value ([pscustomobject]@{B=9;A='More'})
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Number -Address 'B2' -Value (6.5)
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Write -Address 'AA3' -Value 'Erase'
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Clear -Address 'AA2:AA3'
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Format -Address 'A1:B1' -Value 'Header'
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Width -Address 'B' -Value 18
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Freeze -Value 1
Edit-FlowExcel -Path $book -Sheet 'Original' -Action Filter -Address 'A1:B3'
Edit-FlowExcel -Path $book -Sheet 'Summary' -Action Add
Edit-FlowExcel -Path $book -Sheet 'Summary' -Action Table -Address 'Z2' -Value ($rows)
Edit-FlowExcel -Path $book -Sheet 'Summary' -Action Formula -Address 'AA4' -Value 'SUM(AA3:AA3)'
Edit-FlowExcel -Path $book -Sheet 'Summary' -Action ReadFormula -Address 'AA4'
Edit-FlowExcel -Path $book -Sheet 'Summary' -Action LastRow
Read-FlowWorkbook -Path $book -Sheet 'Summary' -Cell 'AA3'
Read-FlowWorkbook -Path $book -Sheet 'Original' -Cell 'AA3'
Read-FlowWorkbook -Path $book -Sheet 'Original' -Cell 'B2'
Read-FlowWorkbook -Path $book -Sheet 'Original' -Cell 'B3'
$hash = (Get-FileHash $book).Hash
try { Edit-FlowExcel -Path $book -Sheet 'Original' -Action Number -Address 'A2' -Value 'invalid' } catch { 'rejected' }
$hash -eq (Get-FileHash $book).Hash",parent,"Workbook.ps1");
            Check(await Run(new Arguments()) && output.Text.Replace("\r","").Trim()=="SUM(AA3:AA3)\n4\n2\n6.5\n9\nrejected\nTrue","Workbook editing: "+output.Text);
            log("Excel edits, append by header, new sheet, formula, layout, rejected edit and original hash passed");

            string sample=Path.Combine(samples,"SupplyReport.ps1");
            string page=Path.Combine(samples,"catalog.html");
            string report=Workflow.Unwrap(File.ReadAllText(sample));
            Check(report==Workflow.Normalize(File.ReadAllText(Path.Combine(samples,"SupplyReport.steps.txt"))).TrimEnd(),"Reopen example");
            File.Copy(page,Path.Combine(dir,"catalog.html"),true);
            File.Copy(Path.Combine(samples,"PriceRows.ps1"),Path.Combine(dir,"PriceRows.ps1"),true);
            var engines=new[]{"Chrome","Edge"}.Where(engine=>new[]{"ProgramFiles","ProgramFiles(x86)","LOCALAPPDATA"}.Any(key=>
                File.Exists(Path.Combine(Environment.GetEnvironmentVariable(key)??"",engine=="Chrome"?@"Google\Chrome\Application\chrome.exe":@"Microsoft\Edge\Application\msedge.exe")))).ToList();
            if(engines.Count==0) {log("Browser integration skipped. Install Chrome or Edge to run it.");return;}
            Load(report,parent,"SupplyReport.ps1");
            Check(steps[1].Kind=="WebTable" && steps[3].Kind=="Child" && steps[6].Kind=="XStyle","Visual integration cards");
            var mapped=Box(steps[3].Values[2]);
            var parentForm=new Form(this,"Run workflow","OK");
            parentForm.Window.Loaded+=delegate {
                parentForm.Window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate {
                    var window=parentForm.Window.OwnedWindows.Cast<System.Windows.Window>().Single();
                    var bar=(StackPanel)((DockPanel)window.Content).Children[0];
                    ((Button)bar.Children[1]).RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
                }));
                MapInputs(parentForm,"PriceRows.ps1",mapped,3);
                parentForm.Window.Close();
            };
            parentForm.Show();
            Check(mapped.Text==steps[3].Values[2],"Child input mapping form");
            foreach(string engine in engines) {
                Load(report,parent,"SupplyReport.ps1");
                var args=new Arguments();args.Values["Engine"]=engine;
                Check(await Run(args) && output.Text.Contains("Sketch pads") && output.Text.Contains("75") && Directory.GetFiles(dir,"Supplies-*.xlsx").Length>0,engine+" report: "+output.Text);
                Get<ComboBox>("Category").SelectedItem="Browser";
                Capture(Path.Combine(dir,"integrations.png"));
                SetLibrary(false);
                log(engine+" table to child workflow to Excel passed");
            }
            Load("$engine = "+Step.Literal(engines[0])+"\n"+@"$browser = Start-FlowBrowser -Url 'catalog.html' -Engine $engine -Mode 'Headless'
Invoke-FlowBrowser -Browser $browser -Action Wait -Selector '#show' -Timeout 2
$links = @(Invoke-FlowBrowser -Browser $browser -Action Links -Selector 'a[href]')
if ($links[0].Text -ne 'Download quantities' -or !$links[0].Url) { throw 'Browser links failed' }
$download = Join-Path $PSScriptRoot ([guid]::NewGuid().ToString('N')+'.csv')
Save-FlowBrowser -Browser $browser -Selector '#export' -Path $download -Timeout 8
if ((Import-Csv -LiteralPath $download).Count -ne 3) { throw 'Browser download failed' }
Invoke-FlowBrowser -Browser $browser -Action Fill -Selector '#team' -Value 'Jo''s'
Invoke-FlowBrowser -Browser $browser -Action Select -Selector '#period' -Value 'May'
Invoke-FlowBrowser -Browser $browser -Action Check -Selector '#tax'
Invoke-FlowBrowser -Browser $browser -Action Uncheck -Selector '#tax'
Invoke-FlowBrowser -Browser $browser -Action Click -Selector '#show'
Invoke-FlowBrowser -Browser $browser -Action Text -Selector 'h2'
Invoke-FlowBrowser -Browser $browser -Action Value -Selector '#period'
Invoke-FlowBrowser -Browser $browser -Action Attribute -Selector '#team' -Value 'id'
Invoke-FlowBrowser -Browser $browser -Action Exists -Selector '#missing'
@(Invoke-FlowBrowser -Browser $browser -Action Texts -Selector 'td').Count
GoTo-FlowBrowser -Browser $browser -Url 'catalog.html' -NewTab
Invoke-FlowBrowser -Browser $browser -Action Title
Connect-FlowTab -Browser $browser -Index 2
Invoke-FlowBrowser -Browser $browser -Action Value -Selector '#team'
$profilePath = $browser.Profile
Stop-FlowBrowser -Browser $browser
Test-Path -LiteralPath $profilePath",parent,"Browser.ps1");
            Check(await Run(new Arguments()) && output.Text.Replace("\r","").Trim()=="Jo's / May\nMay\nteam\nFalse\n9\nStudio supply list\nJo's\nFalse","Browser actions: "+output.Text);
            log("Browser form controls, download, selector reads, tabs and profile cleanup passed");
            File.WriteAllText(Path.Combine(dir,"pick.html"),File.ReadAllText(page)+
                "<script>setInterval(()=>document.querySelector('td').dispatchEvent(new MouseEvent('click',{shiftKey:true,bubbles:true})),250)</script>");
            Load("$env:SHELLFLOW_PICK_URL = 'pick.html'\n$env:SHELLFLOW_PICK_ENGINE = "+Step.Literal(engines[0])+"\n"+
                "$env:SHELLFLOW_PICK_RESULT = Join-Path $PSScriptRoot 'pick.txt'\n$env:SHELLFLOW_PICK_TABLE = '1'\n"+
                Workflow.Resource("PickWeb.ps1").Replace("-Mode Visible","-Mode Headless").Replace("} 120","} 8")+
                "\nGet-Content -LiteralPath $env:SHELLFLOW_PICK_RESULT",parent,"Picker.ps1");
            Check(await Run(new Arguments()) && output.Text.Trim()=="#supplies","CSS picker: "+output.Text);
            log("Browser picker selected the parent table from a cell");
        }
    }
}
