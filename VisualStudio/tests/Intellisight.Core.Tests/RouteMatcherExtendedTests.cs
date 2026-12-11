using System.Collections.Generic;
using Intellisight.Core.Mapping;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class RouteMatcherExtendedTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Returns_false_for_null_or_empty_operation(string operation)
        {
            var method = MethodDescriptor.FromKey("MyApp.Controllers.HomeController.Index");
            Assert.False(RouteMatcher.IsMatch(operation, method));
        }

        [Fact]
        public void Returns_false_for_null_method()
        {
            Assert.False(RouteMatcher.IsMatch("GET /test", null));
        }

        [Fact]
        public void Matches_operation_without_http_verb()
        {
            var method = new MethodDescriptor { FunctionName = "ProcessOrder" };
            Assert.True(RouteMatcher.IsMatch("ProcessOrder", method));
        }

        [Fact]
        public void Conventional_routing_requires_a_verb_prefix()
        {
            var method = new MethodDescriptor
            {
                TypeName = "FooController",
                MethodName = "Bar",
                MethodKey = "MyApp.FooController.Bar",
            };
            Assert.False(RouteMatcher.IsMatch("Foo/Bar", method));
        }

        [Fact]
        public void Query_string_is_stripped_from_path_without_braces()
        {
            var method = new MethodDescriptor
            {
                RouteTemplates = new List<string> { "api/orders" },
                HttpMethods = new List<string> { "GET" },
            };
            Assert.True(RouteMatcher.IsMatch("GET /api/orders?page=1", method));
        }

        [Fact]
        public void Tilde_slash_prefix_is_stripped_from_template()
        {
            var method = new MethodDescriptor
            {
                RouteTemplates = new List<string> { "~/api/items" },
                HttpMethods = new List<string> { "GET" },
            };
            Assert.True(RouteMatcher.IsMatch("GET /api/items", method));
        }

        [Fact]
        public void Action_token_is_expanded_in_template()
        {
            var method = new MethodDescriptor
            {
                TypeName = "ProductsController",
                MethodName = "List",
                MethodKey = "MyApp.ProductsController.List",
                RouteTemplates = new List<string> { "api/[controller]/[action]" },
                HttpMethods = new List<string> { "GET" },
            };
            Assert.True(RouteMatcher.IsMatch("GET /api/Products/List", method));
        }

        [Fact]
        public void Conventional_routing_requires_Controller_suffix()
        {
            var method = new MethodDescriptor
            {
                TypeName = "OrderService",
                MethodName = "Get",
                MethodKey = "MyApp.OrderService.Get",
            };
            Assert.False(RouteMatcher.IsMatch("GET OrderService/Get", method));
        }

        [Fact]
        public void Conventional_routing_requires_exactly_two_segments()
        {
            var method = new MethodDescriptor
            {
                TypeName = "HomeController",
                MethodName = "Index",
                MethodKey = "MyApp.HomeController.Index",
            };
            Assert.False(RouteMatcher.IsMatch("GET /api/Home/Index", method));
        }

        [Fact]
        public void Minimal_api_does_not_fall_back_to_conventional_routing()
        {
            var method = new MethodDescriptor
            {
                IsMinimalApi = true,
                HttpMethods = new List<string> { "GET" },
                RouteTemplates = new List<string> { "/todos" },
            };
            Assert.False(RouteMatcher.IsMatch("GET /other", method));
        }

        [Fact]
        public void Template_with_default_value_segment_matches_shorter_path()
        {
            var method = new MethodDescriptor
            {
                RouteTemplates = new List<string> { "api/items/{format=json}" },
                HttpMethods = new List<string> { "GET" },
            };
            Assert.True(RouteMatcher.IsMatch("GET /api/items", method));
            Assert.True(RouteMatcher.IsMatch("GET /api/items/xml", method));
        }

        [Fact]
        public void Template_with_multiple_optional_segments_matches_various_lengths()
        {
            var method = new MethodDescriptor
            {
                RouteTemplates = new List<string> { "api/{a}/{b?}/{c?}" },
                HttpMethods = new List<string> { "GET" },
            };
            Assert.True(RouteMatcher.IsMatch("GET /api/x", method));
            Assert.True(RouteMatcher.IsMatch("GET /api/x/y", method));
            Assert.True(RouteMatcher.IsMatch("GET /api/x/y/z", method));
            Assert.False(RouteMatcher.IsMatch("GET /api", method));
        }

        [Fact]
        public void Extra_segments_beyond_template_do_not_match()
        {
            var method = new MethodDescriptor
            {
                RouteTemplates = new List<string> { "api/items" },
                HttpMethods = new List<string> { "GET" },
            };
            Assert.False(RouteMatcher.IsMatch("GET /api/items/extra", method));
        }
    }
}
