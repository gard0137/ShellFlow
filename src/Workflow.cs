using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Management.Automation.Language;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowShell {
    static class Workflow {
        public const string Title = "FlowShell Studio";
        public const string Search = "OrderFilter", Apply = "ApplyFilter", Reset = "ResetFilter", Table = "OrderGrid";
        const string Start = "#requires -Version 5.1\n# FlowShell workflow v1\nfunction Invoke-Workflow {\n";
        public static string Resource(string name) {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
                return Normalize(r.ReadToEnd());
        }
        public static string Normalize(string s) { return s.Replace("\r\n", "\n").Replace('\r','\n'); }
        static readonly string End = "\n}\n\n" + Resource("Runtime.ps1").TrimEnd() + "\n";
        public static string Wrap(string body) { return (Start + Normalize(body) + End).Replace("\n", "\r\n"); }
        public static string Unwrap(string file) {
            string s = Normalize(file).TrimEnd() + "\n";
            if (!s.StartsWith(Start, StringComparison.Ordinal) || !s.EndsWith(End, StringComparison.Ordinal) ||
                s.Length < Start.Length + End.Length)
                throw new Exception("Open a FlowShell v1 script with its original runtime. For other scripts, paste the actions into the PowerShell pane.");
            return s.Substring(Start.Length, s.Length - Start.Length - End.Length);
        }
        public static List<Step> Sample() {
            return new List<Step> {
                new Step("Text", Search, "Pending"), new Step("Click", Apply),
                new Step("Table", Table, "rows"), new Step("Code", "", "$rows | Format-Table -AutoSize")
            };
        }
        public static string Body(IEnumerable<Step> steps) { return string.Join("\n", steps.Select(s => s.Source)); }
        public static List<Step> Parse(string body) {
            body = Normalize(body);
            Token[] tokens; ParseError[] errors;
            var tree = Parser.ParseInput(body, out tokens, out errors);
            if (errors.Length > 0) throw new Exception("Line " + errors[0].Extent.StartLineNumber + "  " + errors[0].Message);
            bool hasComments = tokens.Any(t => t.Kind == TokenKind.Comment);
            Parser.ParseInput(Wrap(body), out tokens, out errors);
            if (errors.Length > 0) throw new Exception(errors[0].Message);
            var steps = new List<Step>();
            if (string.IsNullOrWhiteSpace(body)) return steps;
            // Preserve scripts with named blocks, directives or comments as a single movable block.
            if (tree.EndBlock == null || !tree.EndBlock.Unnamed || tree.ParamBlock != null ||
                tree.BeginBlock != null || tree.ProcessBlock != null || tree.DynamicParamBlock != null ||
                tree.EndBlock.Traps != null || tree.UsingStatements.Count > 0 ||
                hasComments) return new List<Step>{new Step("Code","",body)};
            foreach (var stmt in tree.EndBlock.Statements) {
                string raw = stmt.Extent.Text;
                var step = Step.FromAst(stmt) ?? new Step("Code", "", raw);
                step.Original = raw;
                steps.Add(step);
            }
            return steps;
        }
    }

    class Step {
        public string Kind, Window = Workflow.Title, Selector = "Id", Target, Value, Original;
        public Step(string kind, string target, string value = "") { Kind = kind; Target = target; Value = value; }
        public Step Copy() { return (Step)MemberwiseClone(); }
        public bool HasTarget { get { return Kind == "Click" || Kind == "Text" || Kind == "Table"; } }
        public string Label {
            get {
                switch(Kind) {
                    case "Text": return "Set text";
                    case "Click": return "Click";
                    case "Table": return "Extract table";
                    case "Wait": return "Wait";
                    default: return "PowerShell";
                }
            }
        }
        public string Detail {
            get {
                switch(Kind) {
                    case "Text": return Target + "  \u2190  '" + Value + "'";
                    case "Click": return Target + "  \u00b7  " + Window;
                    case "Table": return Target + "  \u2192  $" + Value;
                    case "Wait": return Value + " ms";
                    default: return Value.Trim().Split('\n')[0];
                }
            }
        }
        public static string Literal(string s) {
            return "'" + Regex.Replace(s, "['\u2018\u2019\u201a\u201b]", "$0$0") + "'";
        }
        public string Source {
            get {
                if (Original != null) return Original;
                string selector = " -Window " + Literal(Window) + " -" + Selector + " " + Literal(Target);
                switch (Kind) {
                    case "Text": return "Set-UiText" + selector + " -Text " + Literal(Value);
                    case "Click": return "Invoke-UiClick" + selector;
                    case "Table": return "$" + Value + " = @(Read-UiTable" + selector + ")";
                    case "Wait": return "Start-Sleep -Milliseconds " + Value;
                    default: return Value;
                }
            }
        }
        public void Validate() {
            if (HasTarget && (string.IsNullOrWhiteSpace(Window) || string.IsNullOrWhiteSpace(Target)))
                throw new Exception("Enter both the window title and a selector.");
            if (Kind == "Table" && !Regex.IsMatch(Value, @"^[a-zA-Z_][a-zA-Z0-9_]*\z"))
                throw new Exception("Use a variable name such as rows, without the $.");
            if (Kind == "Wait" && !Regex.IsMatch(Value, @"^[0-9]{1,8}\z"))
                throw new Exception("Enter a whole number from 0 to 99999999.");
            if (Kind == "Code" && string.IsNullOrWhiteSpace(Value)) throw new Exception("Enter a PowerShell statement.");
        }
        // Only literal calls can be edited with a form. Never evaluate pasted expressions.
        public static Step FromAst(StatementAst statement) {
            var assign = statement as AssignmentStatementAst;
            string variable = "";
            if (assign != null) {
                if (assign.Operator != TokenKind.Equals || !Regex.IsMatch(assign.Left.Extent.Text, @"^\$[a-zA-Z_]\w*$")) return null;
                variable = assign.Left.Extent.Text.Substring(1);
                var exp = assign.Right as CommandExpressionAst;
                var array = exp == null ? null : exp.Expression as ArrayExpressionAst;
                if (array == null || array.SubExpression.Statements.Count != 1) return null;
                statement = array.SubExpression.Statements[0];
            }
            var pipe = statement as PipelineAst;
            if (pipe == null || pipe.PipelineElements.Count != 1) return null;
            var cmd = pipe.PipelineElements[0] as CommandAst;
            if (cmd == null || cmd.Redirections.Count != 0 || cmd.InvocationOperator != TokenKind.Unknown) return null;
            var parts = cmd.CommandElements;
            if (parts.Count == 3 && cmd.GetCommandName() == "Start-Sleep" && parts[1].Extent.Text == "-Milliseconds" &&
                assign == null && Regex.IsMatch(parts[2].Extent.Text, @"^[0-9]{1,8}$"))
                return new Step("Wait", "", parts[2].Extent.Text);
            string kind;
            switch (cmd.GetCommandName()) {
                case "Set-UiText": kind = "Text"; break;
                case "Invoke-UiClick": kind = "Click"; break;
                case "Read-UiTable": kind = "Table"; break;
                default: return null;
            }
            if ((kind == "Table") != (assign != null) || parts.Count != (kind == "Text" ? 7 : 5)) return null;
            var args = new Dictionary<string,string>();
            for (int i = 1; i < parts.Count; i += 2) {
                var param = parts[i] as CommandParameterAst;
                var value = parts[i+1] as StringConstantExpressionAst;
                if (param == null || param.Argument != null || value == null || args.ContainsKey(param.ParameterName)) return null;
                args.Add(param.ParameterName, value.Value);
            }
            string key = args.ContainsKey("Id") ? "Id" : "Name";
            if (!args.ContainsKey(key) || !args.ContainsKey("Window") || (kind == "Text" && !args.ContainsKey("Text"))) return null;
            return new Step(kind, args[key], kind == "Text" ? args["Text"] : variable) { Selector = key, Window = args["Window"] };
        }
    }
}
