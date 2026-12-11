using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Intellisight.Core.Mapping;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Intellisight.Editor
{
    /// <summary>A method (or minimal-API endpoint) found in a source file, with its text positions.</summary>
    internal sealed class MethodScan
    {
        public MethodDescriptor Descriptor;
        public int IdentifierStart;
        public int IdentifierLength;
        public int DeclarationStart;
        public int DeclarationEnd;
    }

    /// <summary>
    /// Finds methods, constructors and minimal-API endpoints in C# text using syntax only.
    /// No semantic model is needed, so it is fast and works while the code does not compile.
    /// </summary>
    internal static class CSharpMethodScanner
    {
        private static readonly Dictionary<string, string> HttpAttributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "HttpGet", "GET" }, { "HttpPost", "POST" }, { "HttpPut", "PUT" }, { "HttpDelete", "DELETE" },
            { "HttpPatch", "PATCH" }, { "HttpHead", "HEAD" }, { "HttpOptions", "OPTIONS" },
        };

        private static readonly Dictionary<string, string> MapMethods = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "MapGet", "GET" }, { "MapPost", "POST" }, { "MapPut", "PUT" }, { "MapDelete", "DELETE" }, { "MapPatch", "PATCH" },
        };

        public static List<MethodScan> Scan(string text, CancellationToken cancellationToken)
        {
            var result = new List<MethodScan>();
            var root = CSharpSyntaxTree.ParseText(text, cancellationToken: cancellationToken).GetRoot(cancellationToken);

            foreach (var node in root.DescendantNodes())
            {
                cancellationToken.ThrowIfCancellationRequested();

                MethodScan scan = null;
                if (node is MethodDeclarationSyntax method)
                {
                    scan = FromMember(method, method.Identifier.ValueText, method.Identifier, method.AttributeLists);
                }
                else if (node is ConstructorDeclarationSyntax constructor)
                {
                    var name = constructor.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor";
                    scan = FromMember(constructor, name, constructor.Identifier, constructor.AttributeLists);
                }
                else if (node is InvocationExpressionSyntax invocation)
                {
                    scan = FromMinimalApi(invocation);
                }

                if (scan != null) result.Add(scan);
            }

            return result;
        }

        private static MethodScan FromMember(MemberDeclarationSyntax member, string name, SyntaxToken identifier, SyntaxList<AttributeListSyntax> attributes)
        {
            var types = new List<string>();
            string namespaceName = null;
            TypeDeclarationSyntax containingType = null;

            for (var parent = member.Parent; parent != null; parent = parent.Parent)
            {
                if (parent is TypeDeclarationSyntax type)
                {
                    types.Insert(0, type.Identifier.ValueText);
                    containingType = containingType ?? type;
                }
                else if (parent is BaseNamespaceDeclarationSyntax ns)
                {
                    var part = ns.Name.ToString().Replace(" ", string.Empty);
                    namespaceName = namespaceName == null ? part : part + "." + namespaceName;
                }
            }

            if (containingType == null) return null;

            var descriptor = new MethodDescriptor
            {
                MethodKey = MethodNameNormalizer.FromSource(namespaceName, types.ToArray(), name),
                TypeName = containingType.Identifier.ValueText,
                MethodName = name,
            };

            var methodRoutes = new List<string>();
            var hasHttpAttribute = false;
            var hasBareHttpAttribute = false;

            foreach (var attribute in ReadAttributes(attributes))
            {
                if (HttpAttributes.TryGetValue(attribute.Name, out var verb))
                {
                    hasHttpAttribute = true;
                    AddVerb(descriptor, verb);
                    if (attribute.FirstString != null) methodRoutes.Add(attribute.FirstString);
                    else hasBareHttpAttribute = true;
                }
                else if (attribute.Name == "Route")
                {
                    hasHttpAttribute = true;
                    if (attribute.FirstString != null) methodRoutes.Add(attribute.FirstString);
                }
                else if (attribute.Name == "AcceptVerbs")
                {
                    hasHttpAttribute = true;
                    foreach (var value in attribute.Strings) AddVerb(descriptor, value.ToUpperInvariant());
                }
                else if (attribute.Name == "FunctionName" || attribute.Name == "Function")
                {
                    descriptor.FunctionName = attribute.FirstString;
                }
            }

            var classRoutes = ReadAttributes(containingType.AttributeLists)
                .Where(a => (a.Name == "Route" || a.Name == "RoutePrefix") && a.FirstString != null)
                .Select(a => a.FirstString)
                .ToList();

            // A class-level route only reaches methods that are actions; without an HTTP or
            // route attribute a method is most likely a helper and must not inherit it.
            if (hasHttpAttribute)
            {
                if (methodRoutes.Count == 0 || hasBareHttpAttribute)
                {
                    descriptor.RouteTemplates.AddRange(classRoutes);
                }

                foreach (var route in methodRoutes)
                {
                    if (route.StartsWith("/", StringComparison.Ordinal) || route.StartsWith("~/", StringComparison.Ordinal) || classRoutes.Count == 0)
                    {
                        descriptor.RouteTemplates.Add(route);
                    }
                    else
                    {
                        foreach (var prefix in classRoutes)
                        {
                            descriptor.RouteTemplates.Add(prefix.TrimEnd('/') + "/" + route);
                        }
                    }
                }
            }

            return new MethodScan
            {
                Descriptor = descriptor,
                IdentifierStart = identifier.SpanStart,
                IdentifierLength = identifier.Span.Length,
                DeclarationStart = member.SpanStart,
                DeclarationEnd = member.Span.End,
            };
        }

        /// <summary>app.MapGet("/orders/{id}", ...) and its siblings.</summary>
        private static MethodScan FromMinimalApi(InvocationExpressionSyntax invocation)
        {
            if (!(invocation.Expression is MemberAccessExpressionSyntax access)) return null;
            if (!MapMethods.TryGetValue(access.Name.Identifier.ValueText, out var verb)) return null;

            var first = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression as LiteralExpressionSyntax;
            if (first == null || !first.IsKind(SyntaxKind.StringLiteralExpression)) return null;

            var descriptor = new MethodDescriptor { IsMinimalApi = true };
            descriptor.HttpMethods.Add(verb);
            descriptor.RouteTemplates.Add(first.Token.ValueText);

            return new MethodScan
            {
                Descriptor = descriptor,
                IdentifierStart = access.Name.SpanStart,
                IdentifierLength = access.Name.Span.Length,
                DeclarationStart = invocation.SpanStart,
                DeclarationEnd = invocation.Span.End,
            };
        }

        private static void AddVerb(MethodDescriptor descriptor, string verb)
        {
            if (!descriptor.HttpMethods.Contains(verb)) descriptor.HttpMethods.Add(verb);
        }

        private static IEnumerable<AttributeInfo> ReadAttributes(SyntaxList<AttributeListSyntax> lists)
        {
            foreach (var list in lists)
            {
                foreach (var attribute in list.Attributes)
                {
                    var name = attribute.Name.ToString();
                    var dot = name.LastIndexOf('.');
                    if (dot >= 0) name = name.Substring(dot + 1);
                    if (name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > "Attribute".Length)
                    {
                        name = name.Substring(0, name.Length - "Attribute".Length);
                    }

                    var info = new AttributeInfo { Name = name };
                    if (attribute.ArgumentList != null)
                    {
                        foreach (var argument in attribute.ArgumentList.Arguments)
                        {
                            // Only positional arguments carry the template or verb; skip Name = "..." and Order = 1.
                            if (argument.NameEquals != null || argument.NameColon != null) continue;
                            if (argument.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
                            {
                                info.Strings.Add(literal.Token.ValueText);
                            }
                        }
                    }

                    yield return info;
                }
            }
        }

        private sealed class AttributeInfo
        {
            public string Name;
            public readonly List<string> Strings = new List<string>();
            public string FirstString => Strings.Count > 0 ? Strings[0] : null;
        }
    }
}
