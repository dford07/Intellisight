using System.Linq;
using System.Text.RegularExpressions;
using Intellisight.Core.Models;

namespace Intellisight.Core.Mapping
{
    /// <summary>
    /// Turns the runtime method names found in stack traces into the "Namespace.Type.Method"
    /// form a developer sees in source, undoing compiler-generated names:
    /// async state machines (Type+&lt;Method&gt;d__5.MoveNext), lambdas and display classes
    /// (Type+&lt;&gt;c.&lt;Method&gt;b__3_0), local functions, nested types (Outer+Inner) and generic arity (Repo`1).
    /// </summary>
    public static class MethodNameNormalizer
    {
        private static readonly Regex GeneratedOwner = new Regex(@"(?:^|[+.<])<([A-Za-z_][A-Za-z0-9_]*)>", RegexOptions.Compiled);
        private static readonly Regex GenericArity = new Regex(@"`\d+", RegexOptions.Compiled);
        private static readonly Regex GenericArguments = new Regex(@"\[[^\]]*\]|<[^<>]*>", RegexOptions.Compiled);

        public static string Normalize(string rawMethod)
        {
            if (string.IsNullOrWhiteSpace(rawMethod)) return null;

            var text = rawMethod.Trim();
            if (text.StartsWith("at ")) text = text.Substring(3).Trim();

            var paren = text.IndexOf('(');
            if (paren >= 0) text = text.Substring(0, paren).Trim();
            if (text.Length == 0) return null;

            string type;
            string method;

            var owner = GeneratedOwner.Match(text);
            if (owner.Success)
            {
                // Compiler-generated member: the user's method name sits inside <...>,
                // and everything before the first '<' is the declaring type.
                method = owner.Groups[1].Value;
                var start = owner.Groups[1].Index - 1;
                var displayClass = text.IndexOf("+<", System.StringComparison.Ordinal);
                if (displayClass >= 0 && displayClass < start) start = displayClass;
                type = text.Substring(0, start).TrimEnd('+', '.', '<');
            }
            else if (text.EndsWith("..ctor"))
            {
                type = text.Substring(0, text.Length - "..ctor".Length);
                method = ".ctor";
            }
            else if (text.EndsWith("..cctor"))
            {
                type = text.Substring(0, text.Length - "..cctor".Length);
                method = ".cctor";
            }
            else
            {
                var dot = text.LastIndexOf('.');
                if (dot <= 0 || dot == text.Length - 1) return null;
                type = text.Substring(0, dot);
                method = text.Substring(dot + 1);
            }

            type = CleanType(type);
            method = GenericArguments.Replace(GenericArity.Replace(method, string.Empty), string.Empty);

            if (type.Length == 0 || method.Length == 0) return null;
            return type + "." + method;
        }

        /// <summary>Builds the same key from source: namespace, containing types and member name.</summary>
        public static string FromSource(string namespaceName, string[] containingTypes, string memberName)
        {
            var type = string.Join(".", containingTypes ?? new string[0]);
            if (!string.IsNullOrEmpty(namespaceName))
            {
                type = type.Length == 0 ? namespaceName : namespaceName + "." + type;
            }
            return type.Length == 0 ? memberName : type + "." + memberName;
        }

        private static string CleanType(string type)
        {
            type = GenericArity.Replace(type, string.Empty);
            type = GenericArguments.Replace(type, string.Empty);
            type = type.Replace('+', '.');
            while (type.Contains("..")) type = type.Replace("..", ".");
            return type.Trim('.');
        }
    }

    /// <summary>Decides which method (and line, when symbols were deployed) an exception belongs to.</summary>
    public static class ExceptionLocator
    {
        public static void Resolve(ExceptionIssue issue)
        {
            // The "method" column is Application Insights' own pick of the failing method;
            // fall back to the top stack frame when it is missing.
            var key = MethodNameNormalizer.Normalize(issue.Method);
            if (key == null && issue.Frames.Count > 0)
            {
                key = MethodNameNormalizer.Normalize(issue.Frames[0].Method);
            }

            issue.PrimaryMethodKey = key;

            var frame = FindFrame(issue, key);
            if (frame != null)
            {
                issue.PrimaryFileName = frame.FileName;
                issue.PrimaryLine = frame.Line;
            }
        }

        public static StackFrameInfo FindFrame(ExceptionIssue issue, string methodKey)
        {
            if (methodKey == null) return null;
            return issue.Frames.FirstOrDefault(f =>
                f.Line > 0 &&
                !string.IsNullOrEmpty(f.FileName) &&
                MethodNameNormalizer.Normalize(f.Method) == methodKey);
        }
    }
}
