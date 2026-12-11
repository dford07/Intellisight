using System.Collections.Generic;
using System.Linq;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class CodeIssueIndexExtendedTests
    {
        [Fact]
        public void Build_with_null_snapshot_returns_empty()
        {
            var index = CodeIssueIndex.Build(null, new TracerThresholds());
            Assert.Same(CodeIssueIndex.Empty, index);
        }

        [Fact]
        public void Build_with_null_thresholds_uses_defaults()
        {
            var snapshot = new TelemetrySnapshot
            {
                Operations = { new OperationStats { Name = "GET /test", Count = 100, P95Ms = 2000 } },
            };
            var index = CodeIssueIndex.Build(snapshot, null);
            Assert.True(index.HasData);
            Assert.Contains(index.AllIssues, i => i.Kind == CodeIssueKind.SlowRequest);
        }

        [Fact]
        public void Failing_dependencies_appear_in_all_issues()
        {
            var snapshot = new TelemetrySnapshot
            {
                Dependencies =
                {
                    new DependencyStats { Type = "SQL", Target = "mydb", Name = "SELECT 1", Count = 100, FailedCount = 20, P95Ms = 50 },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var dep = Assert.Single(index.AllIssues, i => i.Kind == CodeIssueKind.FailedDependency);
            Assert.Contains("SQL", dep.Title);
            Assert.Contains("mydb", dep.Title);
        }

        [Fact]
        public void Slow_dependencies_appear_in_all_issues_when_not_failing()
        {
            var snapshot = new TelemetrySnapshot
            {
                Dependencies =
                {
                    new DependencyStats { Name = "GET /api", Count = 100, FailedCount = 0, P95Ms = 5000, AvgMs = 2000 },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var dep = Assert.Single(index.AllIssues, i => i.Kind == CodeIssueKind.SlowDependency);
            Assert.Contains("slow", dep.Title.ToLower());
        }

        [Fact]
        public void Failing_dependency_takes_priority_over_slow()
        {
            var snapshot = new TelemetrySnapshot
            {
                Dependencies =
                {
                    new DependencyStats { Name = "GET /api", Count = 100, FailedCount = 20, P95Ms = 5000 },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            Assert.Single(index.AllIssues, i => i.Kind == CodeIssueKind.FailedDependency);
            Assert.DoesNotContain(index.AllIssues, i => i.Kind == CodeIssueKind.SlowDependency);
        }

        [Fact]
        public void Dependency_label_includes_type_and_target_when_present()
        {
            var snapshot = new TelemetrySnapshot
            {
                Dependencies =
                {
                    new DependencyStats { Type = "HTTP", Target = "api.example.com", Name = "GET /users", Count = 50, FailedCount = 10 },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var issue = index.AllIssues.First(i => i.Kind == CodeIssueKind.FailedDependency);
            Assert.Contains("HTTP", issue.Title);
            Assert.Contains("api.example.com", issue.Title);
        }

        [Fact]
        public void Dependency_label_omits_type_and_target_when_empty()
        {
            var snapshot = new TelemetrySnapshot
            {
                Dependencies =
                {
                    new DependencyStats { Type = "", Target = "", Name = "some-call", Count = 50, FailedCount = 10 },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var issue = index.AllIssues.First(i => i.Kind == CodeIssueKind.FailedDependency);
            Assert.Contains("some-call", issue.Title);
            Assert.DoesNotContain(" @ ", issue.Title);
        }

        [Fact]
        public void Exception_with_no_method_and_no_frames_produces_unkeyed_all_issue()
        {
            var snapshot = new TelemetrySnapshot
            {
                Exceptions =
                {
                    new ExceptionIssue
                    {
                        ProblemId = "p1",
                        Type = "System.OutOfMemoryException",
                        Message = "Out of memory",
                        Method = null,
                        Count = 5,
                    },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var issue = Assert.Single(index.AllIssues, i => i.Kind == CodeIssueKind.Exception);
            Assert.Null(issue.MethodKey);
        }

        [Fact]
        public void Exception_description_includes_operation_name_when_present()
        {
            var exception = new ExceptionIssue
            {
                ProblemId = "p1",
                Type = "System.Exception",
                Message = "fail",
                Method = "MyApp.Svc.Run",
                OperationName = "GET /api/orders",
                Count = 1,
            };
            ExceptionLocator.Resolve(exception);
            var snapshot = new TelemetrySnapshot { Exceptions = { exception } };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var issue = index.AllIssues.First(i => i.Kind == CodeIssueKind.Exception);
            Assert.Contains("GET /api/orders", issue.Description);
        }

        [Fact]
        public void GetExceptions_with_null_key_returns_empty()
        {
            var index = CodeIssueIndex.Build(new TelemetrySnapshot(), new TracerThresholds());
            Assert.Empty(index.GetExceptions(null));
        }

        [Fact]
        public void GetExceptions_with_unknown_key_returns_empty()
        {
            var index = CodeIssueIndex.Build(new TelemetrySnapshot(), new TracerThresholds());
            Assert.Empty(index.GetExceptions("Unknown.Method"));
        }

        [Fact]
        public void GetOperations_with_null_method_returns_empty()
        {
            var snapshot = new TelemetrySnapshot
            {
                Operations = { new OperationStats { Name = "GET /test", Count = 100 } },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            Assert.Empty(index.GetOperations(null));
        }

        [Fact]
        public void GetOperations_with_empty_operations_returns_empty()
        {
            var index = CodeIssueIndex.Build(new TelemetrySnapshot(), new TracerThresholds());
            Assert.Empty(index.GetOperations(MethodDescriptor.FromKey("A.B.C")));
        }

        [Fact]
        public void GetIssues_with_null_method_returns_empty()
        {
            var index = CodeIssueIndex.Build(new TelemetrySnapshot(), new TracerThresholds());
            Assert.Empty(index.GetIssues(null));
        }

        [Fact]
        public void GetIssues_on_empty_index_returns_empty()
        {
            Assert.Empty(CodeIssueIndex.Empty.GetIssues(MethodDescriptor.FromKey("A.B.C")));
        }

        [Fact]
        public void GetIssues_combines_exceptions_and_operation_issues_for_a_method()
        {
            var exception = new ExceptionIssue
            {
                ProblemId = "p1",
                Type = "System.Exception",
                Message = "fail",
                Method = "MyApp.Controllers.OrdersController+<Get>d__1.MoveNext",
                Count = 3,
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Controllers.OrdersController+<Get>d__1.MoveNext", FileName = "OrdersController.cs", Line = 20 },
                },
            };
            ExceptionLocator.Resolve(exception);

            var snapshot = new TelemetrySnapshot
            {
                Exceptions = { exception },
                Operations =
                {
                    new OperationStats { Name = "GET Orders/Get [id]", Count = 100, FailedCount = 10, P95Ms = 2000 },
                },
            };
            var index = CodeIssueIndex.Build(snapshot, new TracerThresholds());
            var method = MethodDescriptor.FromKey("MyApp.Controllers.OrdersController.Get");
            var issues = index.GetIssues(method);

            Assert.Contains(issues, i => i.Kind == CodeIssueKind.Exception);
            Assert.Contains(issues, i => i.Kind == CodeIssueKind.FailedRequest);
            Assert.Contains(issues, i => i.Kind == CodeIssueKind.SlowRequest);
        }
    }
}
