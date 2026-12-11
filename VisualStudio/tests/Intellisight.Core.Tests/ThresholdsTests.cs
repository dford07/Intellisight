using Intellisight.Core.Models;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class TracerThresholdsTests
    {
        private readonly TracerThresholds _thresholds = new TracerThresholds();

        [Fact]
        public void Operation_below_minimum_samples_is_never_slow()
        {
            var op = new OperationStats { Count = 2, P95Ms = 5000 };
            Assert.False(_thresholds.IsSlow(op));
        }

        [Fact]
        public void Operation_at_minimum_samples_and_above_p95_threshold_is_slow()
        {
            var op = new OperationStats { Count = 5, P95Ms = 1000 };
            Assert.True(_thresholds.IsSlow(op));
        }

        [Fact]
        public void Operation_below_p95_threshold_is_not_slow()
        {
            var op = new OperationStats { Count = 100, P95Ms = 999 };
            Assert.False(_thresholds.IsSlow(op));
        }

        [Fact]
        public void Operation_below_minimum_samples_is_never_failing()
        {
            var op = new OperationStats { Count = 2, FailedCount = 2 };
            Assert.False(_thresholds.IsFailing(op));
        }

        [Fact]
        public void Operation_with_zero_failures_is_not_failing()
        {
            var op = new OperationStats { Count = 100, FailedCount = 0 };
            Assert.False(_thresholds.IsFailing(op));
        }

        [Fact]
        public void Operation_above_failure_rate_threshold_is_failing()
        {
            var op = new OperationStats { Count = 100, FailedCount = 6 };
            Assert.True(_thresholds.IsFailing(op));
        }

        [Fact]
        public void Operation_at_exactly_failure_rate_threshold_is_failing()
        {
            var op = new OperationStats { Count = 100, FailedCount = 5 };
            Assert.True(_thresholds.IsFailing(op));
        }

        [Fact]
        public void Operation_just_below_failure_rate_threshold_is_not_failing()
        {
            var op = new OperationStats { Count = 100, FailedCount = 4 };
            Assert.False(_thresholds.IsFailing(op));
        }

        [Fact]
        public void Dependency_below_minimum_samples_is_never_slow()
        {
            var d = new DependencyStats { Count = 2, P95Ms = 5000 };
            Assert.False(_thresholds.IsSlow(d));
        }

        [Fact]
        public void Dependency_above_p95_threshold_is_slow()
        {
            var d = new DependencyStats { Count = 10, P95Ms = 1500 };
            Assert.True(_thresholds.IsSlow(d));
        }

        [Fact]
        public void Dependency_with_zero_failures_is_not_failing()
        {
            var d = new DependencyStats { Count = 100, FailedCount = 0 };
            Assert.False(_thresholds.IsFailing(d));
        }

        [Fact]
        public void Dependency_above_failure_rate_threshold_is_failing()
        {
            var d = new DependencyStats { Count = 100, FailedCount = 10 };
            Assert.True(_thresholds.IsFailing(d));
        }

        [Fact]
        public void Availability_with_no_failures_is_not_unavailable()
        {
            var a = new AvailabilityStats { Total = 100, Failed = 0 };
            Assert.False(_thresholds.IsUnavailable(a));
        }

        [Fact]
        public void Availability_with_zero_total_is_not_unavailable()
        {
            var a = new AvailabilityStats { Total = 0, Failed = 0 };
            Assert.False(_thresholds.IsUnavailable(a));
        }

        [Fact]
        public void Availability_below_threshold_is_unavailable()
        {
            var a = new AvailabilityStats { Total = 100, Failed = 5 };
            Assert.True(_thresholds.IsUnavailable(a));
        }

        [Fact]
        public void Availability_at_threshold_is_not_unavailable()
        {
            var a = new AvailabilityStats { Total = 100, Failed = 1 };
            Assert.False(_thresholds.IsUnavailable(a));
        }
    }
}
