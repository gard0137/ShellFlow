using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
namespace FlowShell {
    class Field {
        public char Type;
        public string Label, Default;
        public Field(string spec) {
            Type=spec[0];
            var parts=spec.Substring(1).Split(new[]{'='},2);
            Label=parts[0]; Default=parts.Length==2?parts[1]:"";
        }
    }
    class Activity {
        public string Kind, Group, Label, Template, Icon, Ink, Fill;
        public Field[] Fields;
        public bool Desktop;
        public string SearchText;
        public bool IsCommand { get {return Kind.Contains("-");} }
        public Regex Pattern;
        public Activity(string[] columns,string[] category) {
            Group=category[0]; Icon=category[1]; Ink=category[2]; Fill=category[3];
            Kind=columns[0]; Label=columns[1]; Desktop=columns[2].Contains("!target");
            Template=columns[2].Replace("!target","-Window ~0 -~1 ~2").Replace("\\n","\n");
            var fields=columns.Skip(3);
            if(Desktop) fields=new[]{"sWindow title","kMatch by=Id","sControl identifier"}.Concat(fields);
            Fields=fields.Select(s=>new Field(s)).ToArray();
            SearchText=Label+" "+Group+" "+Template+" "+string.Join(" ",Fields.Select(f=>f.Label));
            if(IsCommand) {
                SearchText+=" "+CmdCall.Modules[Kind]+" "+string.Join(" ",CmdCall.Commands[Kind]
                    .SelectMany(s=>s.Fields).Select(f=>f.Name).Distinct());
            }
            switch(Kind) {
                case "Text": case "GetText":Icon="\uE8D2";break;
                case "Click":Icon="\uE962";break;
                case "Table":Icon="\uE80A";break;
                case "Select":case "Selection":case "Items":Icon="\uE8FD";break;
                case "Check":case "Checked":Icon="\uE73A";break;
                case "Uncheck":Icon="\uE739";break;
                case "WaitUi":case "WaitGone":case "Wait":Icon="\uE823";break;
                case "Expand":Icon="\uE70D";break;
                case "Collapse":Icon="\uE70E";break;
                case "Focus":Icon="\uE1D2";break;
                case "Exists":Icon="\uE721";break;
                case "Script":Icon="\uE756";break;
            }
            string regex=Regex.Replace(Regex.Escape(Template),@"~(\d+)",m=>{
                int n=int.Parse(m.Groups[1].Value);
                string expr;
                switch(Fields[n].Type) {
                    case 'v': expr=@"[A-Za-z_]\w*"; break;
                    case 'k': expr="Id|Name"; break;
                    case 'n': expr=@"\d+|\$[A-Za-z_]\w*"; break;
                    case 's': case 'f': expr=@"'(?:''|[^'])*'|\$[A-Za-z_]\w*"; break;
                    default: expr=@"[\s\S]+?"; break;
                }
                return "(?<p"+n+">"+expr+")";
            });
            Pattern=new Regex(@"\A"+regex+@"\z",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(75));
        }
    }
    static class Library {
        public static List<Activity> All=new List<Activity>();
        public static Activity[] Recognizers;
        public static List<Activity> Cmdlets=new List<Activity>();
        public static Activity Get(string kind) {return (kind.Contains("-")?Cmdlets:All).First(a=>a.Kind==kind);}
        static Library() {
            string[] category=null;
            var definitions=Workflow.Resource("Integrations.txt")+"\n"+Workflow.Resource("Activities.txt");
            foreach(string line in definitions.Split('\n')) {
                if (line.Length==0 || line[0]=='#') continue;
                if (line.StartsWith("@")) {
                    category=line.Substring(1).Split('^');
                    category[1]=char.ConvertFromUtf32(Convert.ToInt32(category[1],16));
                } else All.Add(new Activity(line.Split('^'),category));
            }
            Recognizers=All.Where(a=>!a.Fields.Any(f=>f.Type=='b')).OrderByDescending(a=>a.Template.Length).ToArray();
            RefreshCommands();
        }
        public static void RefreshCommands() {
            Cmdlets.Clear();
            foreach(string name in CmdCall.Commands.Keys.OrderBy(n=>CmdCall.Modules[n]).ThenBy(n=>n)) {
                string module=CmdCall.Modules[name].Replace("Microsoft.PowerShell.","");
                Cmdlets.Add(new Activity(new[]{name,name.Split('\\').Last(),"~0","bCommand="+name},new[]{module,"\uE756","#365DA8","#E9F0FF"}));
            }
        }
    }
}
