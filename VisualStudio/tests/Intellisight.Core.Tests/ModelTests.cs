using System;
using System.Linq;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class ExceptionIssueShortTypeTests
    {
        [Fact]
        public void Returns_fallback_for_null_type()
        {
            Assert.Equal("Exception", new ExceptionIssue { Type = null }.ShortType);
        }

        [Fact]
        public void Returns_fallback_for_empty_type()
        {
            Assert.Equal("Exception", new ExceptionIssue { Type = "" }.ShortType);
        }

        [Fact]
        public void Returns_part_after_last_dot()
        {
            Assert.Equal("NullReferenceException", new ExceptionIssue { Type = "System.NullReferenceException" }.ShortType);
        }

        [Fact]
        public void Returns_whole_name_when_no_dot()
        {
            Assert.Equal("MyException", new ExceptionIssue { Type = "MyException" }.ShortType);
        }

        [Fact]
        public void Returns_whole_name_when_dot_is_last_character()
        {
            Assert.Equal("Trailing.", new ExceptionIssue { Type = "Trailing." }.ShortType);
        }
    }

    public class OperationStatsTests
    {
        [Fact]
        public void Failure_rate_is_zero_when_count_is_zero()
        {
            var op = new OperationStats { Count = 0, FailedCount = 0 };
            Assert.Equal(0, op.FailureRatePercent);
        }

        [Fact]
        public void Failure_rate_calculates_correctly()
        {
            var op = new OperationStats { Count = 200, FailedCount = 10 };
            Assert.Equal(5, op.FailureRatePercent);
        }
    }

    public class DependencyStatsTests
    {
        [Fact]
        public void Failure_rate_is_zero_when_count_is_zero()
        {
            var d = new DependencyStats { Count = 0, FailedCount = 0 };
            Assert.Equal(0, d.FailureRatePercent);
        }

        [Fact]
        public void Failure_rate_calculates_correctly()
        {
            var d = new DependencyStats { Count = 100, FailedCount = 25 };
            Assert.Equal(25, d.FailureRatePercent);
        }
    }

    public class AvailabilityStatsTests
    {
        [Fact]
        public void Availability_is_100_when_total_is_zero()
        {
            var a = new AvailabilityStats { Total = 0, Failed = 0 };
            Assert.Equal(100, a.AvailabilityPercent);
        }

        [Fact]
        public void Availability_calculates_correctly()
        {
            var a = new AvailabilityStats { Total = 100, Failed = 10 };
            Assert.Equal(90, a.AvailabilityPercent);
        }
    }

    public class TelemetrySnapshotTests
    {
        [Fact]
        public void Overall_availability_is_null_when_no_tests()
        {
            var snapshot = new TelemetrySnapshot();
            Assert.Null(snapshot.OverallAvailabilityPercent);
        }

        [Fact]
        public void Overall_availability_aggregates_across_tests()
        {
            var snapshot = new TelemetrySnapshot
            {
                Availability =
                {
                    new AvailabilityStats { Total = 100, Failed = 10 },
                    new AvailabilityStats { Total = 100, Failed = 0 },
                }
            };
            Assert.Equal(95, snapshot.OverallAvailabilityPercent);
        }
    }

    public class MethodDescriptorTests
    {
        [Fact]
        public void FromKey_with_null_returns_descriptor_with_no_type_or_method()
        {
            var d = MethodDescriptor.FromKey(null);
            Assert.Null(d.TypeName);
            Assert.Null(d.MethodName);
        }

        [Fact]
        public void FromKey_with_empty_returns_descriptor_with_no_type_or_method()
        {
            var d = MethodDescriptor.FromKey("");
            Assert.Null(d.TypeName);
            Assert.Null(d.MethodName);
        }

        [Fact]
        public void FromKey_with_single_part_returns_no_type_or_method()
        {
            var d = MethodDescriptor.FromKey("NoDots");
            Assert.Null(d.TypeName);
            Assert.Null(d.MethodName);
        }

        [Fact]
        public void FromKey_extracts_type_and_method_from_last_two_parts()
        {
            var d = MethodDescriptor.FromKey("MyApp.Controllers.HomeController.Index");
            Assert.Equal("HomeController", d.TypeName);
            Assert.Equal("Index", d.MethodName);
        }

        [Fact]
        public void ControllerName_strips_Controller_suffix()
        {
            var d = new MethodDescriptor { TypeName = "HomeController" };
            Assert.Equal("Home", d.ControllerName);
        }

        [Fact]
        public void ControllerName_returns_full_name_when_no_Controller_suffix()
        {
            var d = new MethodDescriptor { TypeName = "OrderService" };
            Assert.Equal("OrderService", d.ControllerName);
        }

        [Fact]
        public void ControllerName_returns_null_for_null_type()
        {
            var d = new MethodDescriptor { TypeName = null };
            Assert.Null(d.ControllerName);
        }

        [Fact]
        public void ControllerName_returns_null_for_empty_type()
        {
            var d = new MethodDescriptor { TypeName = "" };
            Assert.Null(d.ControllerName);
        }

        [Fact]
        public void ControllerName_does_not_strip_when_name_is_just_Controller()
        {
            var d = new MethodDescriptor { TypeName = "Controller" };
            Assert.Equal("Controller", d.ControllerName);
        }
    }

    public class CodeIssueKindLabelTests
    {
        [Theory]
        [InlineData(CodeIssueKind.Exception, "Exception")]
        [InlineData(CodeIssueKind.FailedRequest, "Failed requests")]
        [InlineData(CodeIssueKind.SlowRequest, "Slow requests")]
        [InlineData(CodeIssueKind.FailedDependency, "Failed dependency")]
        [InlineData(CodeIssueKind.SlowDependency, "Slow dependency")]
        [InlineData(CodeIssueKind.Availability, "Availability")]
        public void KindLabel_maps_every_enum_value(CodeIssueKind kind, string expected)
        {
            var issue = new CodeIssue { Kind = kind };
            Assert.Equal(expected, issue.KindLabel);
        }
    }
}
