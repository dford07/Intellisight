using System;
using System.Collections.Generic;
using System.Linq;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class MethodNameNormalizerTests
    {
        [Theory]
        [InlineData("MyApp.Controllers.HomeController.Index", "MyApp.Controllers.HomeController.Index")]
        [InlineData("MyApp.Services.OrderService+<GetOrderAsync>d__5.MoveNext", "MyApp.Services.OrderService.GetOrderAsync")]
        [InlineData("MyApp.Services.OrderService.<GetOrderAsync>b__0", "MyApp.Services.OrderService.GetOrderAsync")]
        [InlineData("MyApp.Foo+<>c.<Bar>b__3_0", "MyApp.Foo.Bar")]
        [InlineData("MyApp.Foo+<>c__DisplayClass5_0.<Bar>b__0", "MyApp.Foo.Bar")]
        [InlineData("MyApp.Foo+<>c__DisplayClass5_0+<<Bar>b__0>d.MoveNext", "MyApp.Foo.Bar")]
        [InlineData("MyApp.Foo.<Outer>g__Local|5_0", "MyApp.Foo.Outer")]
        [InlineData("MyApp.Repo`1.Get", "MyApp.Repo.Get")]
        [InlineData("MyApp.Repo`1+<GetAsync>d__3.MoveNext", "MyApp.Repo.GetAsync")]
        [InlineData("MyApp.Outer+Inner.Run", "MyApp.Outer.Inner.Run")]
        [InlineData("MyApp.Widget..ctor", "MyApp.Widget..ctor")]
        [InlineData("MyApp.Controllers.HomeController.Index(Int32 id)", "MyApp.Controllers.HomeController.Index")]
        [InlineData("MyApp.Repo<T>.Get", "MyApp.Repo.Get")]
        public void Normalizes_runtime_names_to_source_names(string raw, string expected)
        {
            Assert.Equal(expected, MethodNameNormalizer.Normalize(raw));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("NoDots")]
        public void Returns_null_for_names_without_a_type(string raw)
        {
            Assert.Null(MethodNameNormalizer.Normalize(raw));
        }

        [Fact]
        public void Source_key_matches_normalized_runtime_name()
        {
            var fromSource = MethodNameNormalizer.FromSource("MyApp.Services", new[] { "OrderService" }, "GetOrderAsync");
            var fromTelemetry = MethodNameNormalizer.Normalize("MyApp.Services.OrderService+<GetOrderAsync>d__5.MoveNext");
            Assert.Equal(fromTelemetry, fromSource);
        }
    }

    public class RouteMatcherTests
    {
        private static MethodDescriptor Action(string type, string method, string[] verbs = null, params string[] templates)
        {
            return new MethodDescriptor
            {
                MethodKey = "MyApp.Controllers." + type + "." + method,
                TypeName = type,
                MethodName = method,
                HttpMethods = (verbs ?? new string[0]).ToList(),
                RouteTemplates = templates.ToList(),
            };
        }

        [Theory]
        [InlineData("GET Home/Index", true)]
        [InlineData("GET /Home/Index", true)]
        [InlineData("GET home/index", true)]
        [InlineData("GET Home/About", false)]
        [InlineData("GET Orders/Index", false)]
        public void Matches_conventional_controller_action_names(string operation, bool expected)
        {
            Assert.Equal(expected, RouteMatcher.IsMatch(operation, Action("HomeController", "Index")));
        }

        [Fact]
        public void Matches_web_api_names_with_parameter_suffix()
        {
            Assert.True(RouteMatcher.IsMatch("GET Values/Get [id]", Action("ValuesController", "Get")));
        }

        [Fact]
        public void Drops_async_suffix_like_aspnet_core_does()
        {
            Assert.True(RouteMatcher.IsMatch("GET Orders/GetById [id]", Action("OrdersController", "GetByIdAsync")));
        }

        [Theory]
        [InlineData("GET /api/orders/{id}", true)]
        [InlineData("GET api/Orders/{id}", true)]
        [InlineData("GET /api/orders/42", true)]
        [InlineData("POST /api/orders/{id}", false)]
        [InlineData("GET /api/orders", false)]
        [InlineData("GET /api/customers/{id}", false)]
        public void Matches_attribute_route_templates(string operation, bool expected)
        {
            var method = Action("OrdersController", "Get", new[] { "GET" }, "api/[controller]/{id:int}");
            Assert.Equal(expected, RouteMatcher.IsMatch(operation, method));
        }

        [Fact]
        public void Optional_and_catch_all_segments_match()
        {
            var optional = Action("OrdersController", "List", new[] { "GET" }, "api/orders/{page?}");
            Assert.True(RouteMatcher.IsMatch("GET /api/orders", optional));
            Assert.True(RouteMatcher.IsMatch("GET /api/orders/{page}", optional));

            var catchAll = Action("FilesController", "Get", new[] { "GET" }, "files/{*path}");
            Assert.True(RouteMatcher.IsMatch("GET /files/a/b/c", catchAll));
        }

        [Fact]
        public void Attribute_routed_actions_do_not_match_rooted_conventional_paths()
        {
            var method = Action("OrdersController", "Get", new[] { "GET" }, "api/v2/orders");
            Assert.False(RouteMatcher.IsMatch("GET /Orders/Get", method));
        }

        [Fact]
        public void Matches_minimal_api_endpoints_by_template_only()
        {
            var endpoint = new MethodDescriptor { IsMinimalApi = true };
            endpoint.HttpMethods.Add("GET");
            endpoint.RouteTemplates.Add("/todos/{id}");

            Assert.True(RouteMatcher.IsMatch("GET /todos/{id}", endpoint));
            Assert.False(RouteMatcher.IsMatch("DELETE /todos/{id}", endpoint));
            Assert.False(RouteMatcher.IsMatch("GET /todos", endpoint));
        }

        [Fact]
        public void Matches_azure_functions_by_name()
        {
            var function = new MethodDescriptor { TypeName = "Functions", MethodName = "Run", FunctionName = "ProcessOrder" };
            Assert.True(RouteMatcher.IsMatch("ProcessOrder", function));
            Assert.False(RouteMatcher.IsMatch("SendEmail", function));
        }
    }

    public class CodeIssueIndexTests
    {
        private static TelemetrySnapshot Snapshot()
        {
            var exception = new ExceptionIssue
            {
                ProblemId = "p1",
                Type = "System.NullReferenceException",
                Message = "Object reference not set to an instance of an object.",
                Method = "MyApp.Services.OrderService+<GetOrderAsync>d__5.MoveNext",
                Count = 42,
                AffectedUsers = 7,
                LastSeen = DateTimeOffset.UtcNow.AddMinutes(-5),
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Level = 0, Method = "MyApp.Data.Repo`1.Find", FileName = @"D:\a\1\s\src\MyApp\Data\Repo.cs", Line = 31 },
                    new StackFrameInfo { Level = 1, Method = "MyApp.Services.OrderService+<GetOrderAsync>d__5.MoveNext", FileName = @"D:\a\1\s\src\MyApp\Services\OrderService.cs", Line = 88 },
                },
            };
            ExceptionLocator.Resolve(exception);

            return new TelemetrySnapshot
            {
                Exceptions = { exception },
                Operations =
                {
                    new OperationStats { Name = "GET Orders/Get [id]", Count = 1000, FailedCount = 120, AvgMs = 400, P50Ms = 300, P95Ms = 2500, P99Ms = 4000 },
                    new OperationStats { Name = "GET Home/Index", Count = 5000, FailedCount = 0, AvgMs = 20, P50Ms = 15, P95Ms = 60, P99Ms = 90 },
                    new OperationStats { Name = "GET Rare/Slow", Count = 2, FailedCount = 0, AvgMs = 9000, P50Ms = 9000, P95Ms = 9000, P99Ms = 9000 },
                },
                Availability =
                {
                    new AvailabilityStats { TestName = "Home page", Location = "West Europe", Total = 100, Failed = 10 },
                    new AvailabilityStats { TestName = "Home page", Location = "East US", Total = 100, Failed = 0 },
                },
            };
        }

        [Fact]
        public void Exception_is_attributed_to_blamed_method_and_to_thrower_with_their_lines()
        {
            var index = CodeIssueIndex.Build(Snapshot(), new TracerThresholds());

            var blamed = Assert.Single(index.GetExceptions("MyApp.Services.OrderService.GetOrderAsync"));
            Assert.Equal(88, blamed.Line);
            Assert.Equal(42, blamed.Count);

            var thrower = Assert.Single(index.GetExceptions("MyApp.Data.Repo.Find"));
            Assert.Equal(31, thrower.Line);
        }

        [Fact]
        public void Slow_and_failing_requests_are_flagged_on_the_matching_action_only()
        {
            var index = CodeIssueIndex.Build(Snapshot(), new TracerThresholds());

            var orders = MethodDescriptor.FromKey("MyApp.Controllers.OrdersController.Get");
            var kinds = index.GetIssues(orders).Select(i => i.Kind).ToList();
            Assert.Contains(CodeIssueKind.FailedRequest, kinds);
            Assert.Contains(CodeIssueKind.SlowRequest, kinds);

            var home = MethodDescriptor.FromKey("MyApp.Controllers.HomeController.Index");
            Assert.Empty(index.GetIssues(home));
            Assert.Single(index.GetOperations(home));
        }

        [Fact]
        public void Operations_below_minimum_samples_are_not_flagged()
        {
            var index = CodeIssueIndex.Build(Snapshot(), new TracerThresholds());
            var rare = MethodDescriptor.FromKey("MyApp.Controllers.RareController.Slow");
            Assert.Empty(index.GetIssues(rare));
        }

        [Fact]
        public void All_issues_include_failing_availability_tests_only()
        {
            var index = CodeIssueIndex.Build(Snapshot(), new TracerThresholds());
            var availability = index.AllIssues.Where(i => i.Kind == CodeIssueKind.Availability).ToList();

            var issue = Assert.Single(availability);
            Assert.Contains("West Europe", issue.Title);
        }

        [Fact]
        public void Empty_index_has_no_data_and_each_build_gets_a_new_version()
        {
            Assert.False(CodeIssueIndex.Empty.HasData);
            Assert.Empty(CodeIssueIndex.Empty.GetIssues(MethodDescriptor.FromKey("A.B.C")));

            var first = CodeIssueIndex.Build(Snapshot(), new TracerThresholds());
            var second = CodeIssueIndex.Build(Snapshot(), new TracerThresholds());
            Assert.NotEqual(first.Version, second.Version);
        }
    }
}
