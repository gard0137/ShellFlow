using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Management.Automation.Language;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace ShellFlow {
    class Workflow {
        public const string Product="ShellFlow";
        public const string Title=Product+" Studio";
        // Only used to recognize earlier script formats and the previous catalog location.
        internal const string LegacyProduct="FlowShell";
        public static string Normalize(string s) {return s.Replace("\r\n","\n").Replace('\r','\n');}
        public static string Resource(string name) {
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
                return Normalize(reader.ReadToEnd());
        }
        public static string Sample {get {return Resource("Names.ps1").TrimEnd();}}
        static readonly string[] Helpers={"Runtime.ps1","Windows.ps1","Dialogs.ps1","Workbook.ps1","Files.ps1",
            "Excel.ps1","Browser.ps1","Child.ps1"};
        static readonly string[] Modules=Helpers.Select(s=>Resource(s).TrimEnd()+"\n").ToArray();
        static readonly string[] LegacyModules=Modules.Select(s=>s.Replace(Product,LegacyProduct)).ToArray();
        public string Header="", Original;
        public List<Step> Steps=new List<Step>();
        public ParamBlockAst Parameters;
        public IEnumerable<ParameterAst> Inputs {
            get {return Parameters==null?Enumerable.Empty<ParameterAst>():Parameters.Parameters.AsEnumerable();}
        }
        public string Compose() {return Header+string.Join("\n",Steps.Select(s=>s.Source));}
        public static ScriptBlockAst Syntax(string body) {
            Token[] tokens; ParseError[] errors;
            var tree=Parser.ParseInput(body,out tokens,out errors);
            if(errors.Length>0) throw new Exception("Line "+errors[0].Extent.StartLineNumber+"  "+errors[0].Message);
            return tree;
        }
        public static Workflow Parse(string body) {
            body=Normalize(body);
            var tree=Syntax(body);
            var doc=new Workflow{Original=body,Parameters=tree.ParamBlock};
            int offset=tree.ParamBlock!=null?tree.ParamBlock.Extent.EndOffset:0;
            if(offset>0) {
                doc.Header=body.Substring(0,offset)+"\n\n";
                if(body.Length>offset && body[offset]==';') offset++;
            }
            if(tree.EndBlock==null || !tree.EndBlock.Unnamed || tree.EndBlock.Traps!=null ||
                tree.BeginBlock!=null || tree.ProcessBlock!=null || tree.DynamicParamBlock!=null || tree.UsingStatements.Count>0) {
                doc.Steps.Add(new Step("Script",body.Substring(offset)));
                return doc;
            }
            foreach(var statement in tree.EndBlock.Statements) {
                var span=statement.Extent;
                string gap=body.Substring(offset,span.StartOffset-offset);
                if(gap.Trim(' ','\t','\n',';').Length>0) doc.Steps.Add(new Step("Script",gap.Trim('\n')));
                doc.Steps.Add(Step.FromStatement(statement));
                offset=span.EndOffset;
            }
            string tail=body.Substring(offset).Trim('\n');
            if(tail.Trim(' ','\t',';').Length>0) doc.Steps.Add(new Step("Script",tail));
            return doc;
        }
        // Plain scripts stay plain. A desktop script carries its UI Automation functions after param().
        const string BrowserStart="# ShellFlow browser lifetime\ntry {\n";
        const string BrowserEnd="\n} finally { foreach ($flowSession in @($script:FlowSessions)) { Stop-FlowBrowser $flowSession } }\n# End ShellFlow browser lifetime";
        public static string Wrap(string body) {
            body=Normalize(body);
            var tree=Syntax(body);
            var commands=tree.FindAll(a=>a is CommandAst,true).Cast<CommandAst>()
                .Select(a=>a.GetCommandName()).Where(name=>name!=null).ToArray();
            Func<string,bool> calls=pattern=>commands.Any(name=>Regex.IsMatch(name,pattern,RegexOptions.IgnoreCase));
            bool element=calls("-FlowElement");
            bool excel=calls("-FlowExcel$");
            bool[] need={element || calls(@"^(Set|Get|Read|Invoke|Select|Wait|Show|Test|Find)-Ui[A-Za-z]+$"),
                element || calls("-FlowWindow$"),calls("-FlowDialog$"),excel || calls("-FlowWorkbook$"),calls("-FlowFile$"),
                excel,calls("-FlowBrowser$|^Connect-FlowTab$"),calls("-FlowChild$")};
            var modules=Modules.Where((text,i)=>need[i] && !body.Contains(text.Split('\n')[0])
                && !body.Contains(LegacyModules[i].Split('\n')[0])).ToList();
            if(modules.Count>0) {
                int pos=tree.ParamBlock!=null?tree.ParamBlock.Extent.EndOffset:
                    tree.EndBlock!=null && tree.EndBlock.Statements.Count>0 ? tree.EndBlock.Statements[0].Extent.StartOffset : 0;
                if(tree.BeginBlock!=null || tree.ProcessBlock!=null || (tree.EndBlock!=null && !tree.EndBlock.Unnamed)) {
                    if(tree.BeginBlock==null) throw new Exception("Add a begin { } block for helper functions in a script with named blocks.");
                    pos=body.IndexOf('{',tree.BeginBlock.Extent.StartOffset)+1;
                }
                if(modules.Contains(Modules[6]) && tree.EndBlock!=null && tree.EndBlock.Unnamed && tree.UsingStatements.Count==0)
                    body=body.Insert(pos,BrowserStart)+BrowserEnd;
                body=body.Insert(pos,(pos==0?"":"\n")+string.Join("\n",modules));
                Syntax(body);
            }
            return body.Replace("\n","\r\n");
        }
        public static string Unwrap(string file) {
            string body=Normalize(file);
            const string v1="#requires -Version 5.1\n# "+LegacyProduct+" workflow v1\nfunction Invoke-Workflow {\n";
            const string end="\n}\n\n#region "+LegacyProduct+" runtime v1";
            int k=body.LastIndexOf(end,StringComparison.Ordinal);
            if(body.StartsWith(v1,StringComparison.Ordinal) && k>=v1.Length) {
                using(var hash=System.Security.Cryptography.SHA256.Create()) {
                    var digest=Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(body.Substring(k+4).TrimEnd())));
                    if(digest=="og9+zGKDl5UD9DZLxLhie0RrF92B489OyzEqVtGz59M=")
                        return body.Substring(v1.Length,k-v1.Length);
                }
                throw new Exception("This legacy file has a modified runtime. Copy the actions into a new workflow to preserve your original file.");
            }
            // Match only exact generated helpers. User code and literal strings keep their spelling.
            if(body.Contains("#region "+LegacyProduct+" "))
                body=StripHelpers(body,LegacyModules,BrowserStart.Replace(Product,LegacyProduct),BrowserEnd.Replace(Product,LegacyProduct));
            return StripHelpers(body,Modules,BrowserStart,BrowserEnd);
        }
        static string StripHelpers(string body,string[] helpers,string start,string end) {
            int guard=body.IndexOf(start,StringComparison.Ordinal);
            if(guard>=0 && body.TrimEnd().EndsWith(end,StringComparison.Ordinal) && body.Contains(helpers[6]))
                body=body.Remove(body.LastIndexOf(end,StringComparison.Ordinal),end.Length).Remove(guard,start.Length);
            foreach(var helper in helpers.Reverse()) {
                int index=body.IndexOf(helper,StringComparison.Ordinal);
                if(index<0) continue;
                int gap=index>0 && body[index-1]=='\n'?1:0;
                body=body.Remove(index-gap,helper.Length+gap);
            }
            return body;
        }
    }

    class Step {
        public Activity Spec;
        public string Original;
        public string[] Values;
        public string Kind {get{return Spec.Kind;}}
        public string Label {get{return Spec.Label;}}
        public string OutputName {
            get {
                var m=Regex.Match(Source,@"^\$([A-Za-z_]\w*)\s*=(?!=)");
                return m.Success?m.Groups[1].Value:null;
            }
        }
        public string Detail {
            get {
                if(Spec.Desktop) {
                    string suffix=Values.Length>3 ? (Spec.Fields[3].Type=='v'?"  →  $":"  ·  ")+Values[3] : "  ·  "+Values[0];
                    return Values[2]+suffix;
                }
                if(OutputName!=null && !Spec.IsCommand && Kind!="Script") {
                    string args=string.Join("  ·  ",Values.Where((v,i)=>Spec.Fields[i].Type!='v'));
                    if(args.Length>0) return args+"  →  $"+OutputName;
                }
                return Source.Trim().Split('\n')[0];
            }
        }
        public Step(string kind,params string[] values) {
            Spec=Library.Get(kind);
            Values=Spec.Fields.Select(f=>f.Default).ToArray();
            Array.Copy(values,Values,Math.Min(values.Length,Values.Length));
        }
        public Step Copy() {return new Step(Kind,Values);}
        public static string Literal(string s) {return "'"+Regex.Replace(s,"['\u2018\u2019\u201a\u201b]","$0$0")+"'";}
        public static string AsText(string s) {return s.StartsWith("$")?"$"+s:s;}
        string Encode(int n) {
            string s=Values[n];
            switch(Spec.Fields[n].Type) {
                case 's': case 'f':
                    return Regex.IsMatch(s,@"^\$[A-Za-z_]\w*\z") ? s : Literal(s.StartsWith("$$")?s.Substring(1):s);
                case 'v': return s.TrimStart('$');
                default:return s;
            }
        }
        public string Source {get{return Original??Regex.Replace(Spec.Template,@"~(\d+)",m=>Encode(int.Parse(m.Groups[1].Value)));}}
        public void Validate() {
            for(int i=0;i<Values.Length;i++) {
                var f=Spec.Fields[i]; string v=Values[i];
                if(f.Type=='v' && !Regex.IsMatch(v,@"^\$?[A-Za-z_]\w*\z")) throw new Exception("Use a variable name such as result.");
                if(f.Type=='n' && !Regex.IsMatch(v,@"^(?:[0-9]{1,9}|\$[a-zA-Z_]\w*)\z")) throw new Exception("Use a non-negative whole number or $variable.");
                if(f.Type=='k' && v!="Id" && v!="Name") throw new Exception("Choose Id or Name.");
                if((f.Label=="CSS selector" || f.Label=="URL or local HTML path") && string.IsNullOrWhiteSpace(v))
                    throw new Exception("Enter a value for "+f.Label+".");
                if(f.Type=='b' && Kind!="Script" && !Spec.IsCommand) continue;
                if(string.IsNullOrWhiteSpace(v) && (f.Type!='s' || (Spec.Desktop && i<3))) throw new Exception("Enter a value for "+f.Label+".");
            }
            var tree=Workflow.Syntax(Source);
            if(Kind!="Script" && (tree.EndBlock==null || tree.EndBlock.Statements.Count!=1)) throw new Exception("Enter a single expression or use a PowerShell code step.");
        }
        // Branch boundaries come from the PowerShell parser. A regex cannot reliably
        // distinguish an inner else/catch from the one belonging to the outer block.
        static string Inner(StatementBlockAst block) {
            var text=block.Extent.Text;
            return text.Substring(1,text.Length-2).Trim('\n');
        }
        public static Step FromStatement(StatementAst statement) {
            string raw=statement.Extent.Text;
            Step step=null;
            var branch=statement as IfStatementAst;
            var loop=statement as ForEachStatementAst;
            var test=statement as WhileStatementAst;
            var guard=statement as TryStatementAst;
            if(branch!=null && branch.Clauses.Count==1) {
                var part=branch.Clauses[0];
                step=branch.ElseClause==null ? new Step("If",part.Item1.Extent.Text,Inner(part.Item2)) :
                    new Step("Else",part.Item1.Extent.Text,Inner(part.Item2),Inner(branch.ElseClause));
            } else if(loop!=null && loop.Flags==ForEachFlags.None && string.IsNullOrEmpty(loop.Label) &&
                      Regex.IsMatch(loop.Variable.Extent.Text,@"^\$[A-Za-z_]\w*$")) {
                string expr=loop.Condition.Extent.Text;
                var repeat=Regex.Match(expr,@"^1\.\.\((\d+|\$[a-zA-Z_]\w*)\)$");
                step=new Step(repeat.Success?"Repeat":"For",loop.Variable.VariablePath.UserPath,
                    repeat.Success?repeat.Groups[1].Value:expr,Inner(loop.Body));
            } else if(test!=null && string.IsNullOrEmpty(test.Label)) {
                step=new Step("While",test.Condition.Extent.Text,Inner(test.Body));
            } else if(guard!=null && guard.Finally==null && guard.CatchClauses.Count==1 &&
                      guard.CatchClauses[0].CatchTypes.Count==0) {
                step=new Step("Try",Inner(guard.Body),Inner(guard.CatchClauses[0].Body));
            }
            if(step==null) return Recognize(raw);
            if(step.Source!=raw) step.Original=raw;
            return step;
        }
        public static Step Recognize(string raw) {
            foreach(var spec in Library.Recognizers) {
                Match m;
                try {m=spec.Pattern.Match(raw);} catch(RegexMatchTimeoutException) {break;}
                if(!m.Success) continue;
                var step=new Step(spec.Kind);
                for(int i=0;i<step.Values.Length;i++) {
                    string value=m.Groups["p"+i].Value;
                    if("sf".Contains(spec.Fields[i].Type) && value.StartsWith("'"))
                        value=AsText(value.Substring(1,value.Length-2).Replace("''","'"));
                    step.Values[i]=value;
                }
                if(step.Source==raw) return step;
            }
            string name;
            if(CmdCall.Decode(raw,out name)!=null) return new Step(name,raw);
            return new Step("Script",raw);
        }
    }
}
