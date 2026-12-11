using System;
using System.Collections.Generic;
using System.Linq;

namespace Intellisight.Core.Mapping
{
    /// <summary>What the editor knows about a method (or minimal-API endpoint) from its source.</summary>
    public sealed class MethodDescriptor
    {
        /// <summary>"Namespace.Type.Method"; null for minimal-API endpoints, which have no method.</summary>
        public string MethodKey { get; set; }

        public string TypeName { get; set; }
        public string MethodName { get; set; }

        /// <summary>HTTP verbs from [HttpGet] and friends; empty means "any verb".</summary>
        public List<string> HttpMethods { get; set; } = new List<string>();

        /// <summary>Full route templates (class route + method route), still containing [controller]/[action] tokens.</summary>
        public List<string> RouteTemplates { get; set; } = new List<string>();

        /// <summary>Azure Functions name from [FunctionName] or [Function].</summary>
        public string FunctionName { get; set; }

        public bool IsMinimalApi { get; set; }

        public string ControllerName
        {
            get
            {
                if (string.IsNullOrEmpty(TypeName)) return null;
                return TypeName.EndsWith("Controller", StringComparison.Ordinal) && TypeName.Length > "Controller".Length
                    ? TypeName.Substring(0, TypeName.Length - "Controller".Length)
                    : TypeName;
            }
        }

        /// <summary>A descriptor with only what can be derived from the method key (no attributes).</summary>
        public static MethodDescriptor FromKey(string methodKey)
        {
            var descriptor = new MethodDescriptor { MethodKey = methodKey };
            if (string.IsNullOrEmpty(methodKey)) return descriptor;

            var parts = methodKey.Split('.');
            if (parts.Length >= 2)
            {
                descriptor.MethodName = parts[parts.Length - 1];
                descriptor.TypeName = parts[parts.Length - 2];
            }
            return descriptor;
        }
    }

    /// <summary>
    /// Matches Application Insights request names to source methods. Handles the common shapes:
    /// "GET Home/Index" and "GET Values/Get [id]" (ASP.NET MVC / Web API), "GET /api/orders/{id}"
    /// (ASP.NET Core route templates and minimal APIs) and Azure Functions names.
    /// </summary>
    public static class RouteMatcher
    {
        private static readonly HashSet<string> Verbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "GET", "POST", "PUT", "DELETE", "PATCH", "HEAD", "OPTIONS",
        };

        public static bool IsMatch(string operationName, MethodDescriptor method)
        {
            if (string.IsNullOrWhiteSpace(operationName) || method == null) return false;

            var name = operationName.Trim();

            if (!string.IsNullOrEmpty(method.FunctionName) &&
                string.Equals(name, method.FunctionName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            SplitVerb(name, out var verb, out var path);

            if (verb != null && method.HttpMethods.Count > 0 &&
                !method.HttpMethods.Contains(verb, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            // Web API appends the parameter list: "Values/Get [id]".
            var bracket = path.IndexOf(" [", StringComparison.Ordinal);
            if (bracket >= 0) path = path.Substring(0, bracket);

            var rooted = path.StartsWith("/", StringComparison.Ordinal);
            var segments = Split(path);

            foreach (var template in method.RouteTemplates)
            {
                if (TemplateMatches(segments, Split(ExpandTokens(template, method))))
                {
                    return true;
                }
            }

            if (method.IsMinimalApi || verb == null) return false;

            // Conventional routing: {controller}/{action}. Skipped for rooted paths when the
            // method has attribute routes, because attribute-routed actions are not reachable conventionally.
            if (rooted && method.RouteTemplates.Count > 0) return false;

            return segments.Length == 2 && MatchesConvention(segments[0], segments[1], method);
        }

        private static bool MatchesConvention(string controller, string action, MethodDescriptor method)
        {
            if (method.TypeName == null || method.MethodName == null) return false;
            if (!method.TypeName.EndsWith("Controller", StringComparison.Ordinal)) return false;
            if (!string.Equals(controller, method.ControllerName, StringComparison.OrdinalIgnoreCase)) return false;

            if (string.Equals(action, method.MethodName, StringComparison.OrdinalIgnoreCase)) return true;

            // ASP.NET Core drops the "Async" suffix from action names by default.
            return method.MethodName.EndsWith("Async", StringComparison.Ordinal) &&
                   string.Equals(action, method.MethodName.Substring(0, method.MethodName.Length - 5), StringComparison.OrdinalIgnoreCase);
        }

        private static void SplitVerb(string name, out string verb, out string path)
        {
            var space = name.IndexOf(' ');
            if (space > 0 && Verbs.Contains(name.Substring(0, space)))
            {
                verb = name.Substring(0, space).ToUpperInvariant();
                path = name.Substring(space + 1).Trim();
            }
            else
            {
                verb = null;
                path = name;
            }
        }

        private static string ExpandTokens(string template, MethodDescriptor method)
        {
            var result = template ?? string.Empty;
            if (method.ControllerName != null)
            {
                result = ReplaceIgnoreCase(result, "[controller]", method.ControllerName);
            }
            if (method.MethodName != null)
            {
                result = ReplaceIgnoreCase(result, "[action]", method.MethodName);
            }
            return result;
        }

        private static string ReplaceIgnoreCase(string text, string token, string value)
        {
            var index = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            while (index >= 0)
            {
                text = text.Substring(0, index) + value + text.Substring(index + token.Length);
                index = text.IndexOf(token, index + value.Length, StringComparison.OrdinalIgnoreCase);
            }
            return text;
        }

        private static string[] Split(string path)
        {
            if (string.IsNullOrEmpty(path)) return new string[0];

            var query = path.IndexOf('?');
            // A '?' inside braces marks an optional parameter, not a query string.
            if (query >= 0 && path.IndexOf('{') < 0) path = path.Substring(0, query);

            if (path.StartsWith("~/", StringComparison.Ordinal)) path = path.Substring(2);
            return path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool IsParameter(string segment) => segment.IndexOf('{') >= 0;

        private static bool IsCatchAll(string segment) => segment.StartsWith("{*", StringComparison.Ordinal);

        private static bool IsOptional(string segment) =>
            IsParameter(segment) && (segment.IndexOf('?') >= 0 || segment.IndexOf('=') >= 0);

        private static bool TemplateMatches(string[] operation, string[] template)
        {
            for (var i = 0; i < template.Length; i++)
            {
                var segment = template[i];
                if (IsCatchAll(segment)) return true;

                if (i >= operation.Length)
                {
                    // The request name is shorter: fine only if the rest of the template is optional.
                    for (var j = i; j < template.Length; j++)
                    {
                        if (!IsOptional(template[j])) return false;
                    }
                    return true;
                }

                if (IsParameter(segment)) continue;

                if (!string.Equals(segment, operation[i], StringComparison.OrdinalIgnoreCase)) return false;
            }

            return operation.Length == template.Length;
        }
    }
}
