using Intellisight.Core.Models;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class TelemetryFormatDurationTests
    {
        [Theory]
        [InlineData(0, "0 ms")]
        [InlineData(-1, "0 ms")]
        [InlineData(double.NaN, "0 ms")]
        public void Returns_zero_for_non_positive_and_NaN(double ms, string expected)
        {
            Assert.Equal(expected, TelemetryFormat.Duration(ms));
        }

        [Theory]
        [InlineData(1, "1 ms")]
        [InlineData(500, "500 ms")]
        [InlineData(999, "999 ms")]
        public void Formats_as_milliseconds_below_one_second(double ms, string expected)
        {
            Assert.Equal(expected, TelemetryFormat.Duration(ms));
        }

        [Theory]
        [InlineData(1000, "1.00 s")]
        [InlineData(2500, "2.50 s")]
        [InlineData(59999, "60.00 s")]
        public void Formats_as_seconds_below_one_minute(double ms, string expected)
        {
            Assert.Equal(expected, TelemetryFormat.Duration(ms));
        }

        [Theory]
        [InlineData(60000, "1.0 min")]
        [InlineData(150000, "2.5 min")]
        public void Formats_as_minutes_at_or_above_one_minute(double ms, string expected)
        {
            Assert.Equal(expected, TelemetryFormat.Duration(ms));
        }
    }

    public class TelemetryFormatPercentTests
    {
        [Fact]
        public void Zero_uses_no_decimal_place()
        {
            Assert.Equal("0%", TelemetryFormat.Percent(0));
        }

        [Fact]
        public void Values_below_ten_use_one_decimal_place()
        {
            Assert.Equal("5.3%", TelemetryFormat.Percent(5.3));
        }

        [Fact]
        public void Values_at_or_above_ten_use_no_decimal_place()
        {
            Assert.Equal("10%", TelemetryFormat.Percent(10));
            Assert.Equal("100%", TelemetryFormat.Percent(99.9));
        }
    }

    public class TelemetryFormatTruncateTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData("", "")]
        public void Returns_empty_for_null_or_empty(string input, string expected)
        {
            Assert.Equal(expected, TelemetryFormat.Truncate(input, 100));
        }

        [Fact]
        public void Returns_text_unchanged_when_within_limit()
        {
            Assert.Equal("short", TelemetryFormat.Truncate("short", 100));
        }

        [Fact]
        public void Truncates_with_ellipsis_when_over_limit()
        {
            var result = TelemetryFormat.Truncate("Hello, World!", 6);
            Assert.Equal("Hello…", result);
        }

        [Fact]
        public void Replaces_newlines_with_spaces()
        {
            Assert.Equal("line1  line2 line3", TelemetryFormat.Truncate("line1\r\nline2\nline3", 100));
        }

        [Fact]
        public void Replaces_bare_newline_with_space()
        {
            Assert.Equal("a b", TelemetryFormat.Truncate("a\nb", 100));
        }
    }

    public class TelemetryFormatAgoTests
    {
        [Fact]
        public void Returns_empty_for_null()
        {
            Assert.Equal(string.Empty, TelemetryFormat.Ago(null));
        }

        [Fact]
        public void Returns_just_now_for_recent_times()
        {
            Assert.Equal("just now", TelemetryFormat.Ago(System.DateTimeOffset.UtcNow));
        }

        [Fact]
        public void Returns_minutes_for_times_under_an_hour()
        {
            var result = TelemetryFormat.Ago(System.DateTimeOffset.UtcNow.AddMinutes(-30));
            Assert.Equal("30 min ago", result);
        }

        [Fact]
        public void Returns_hours_for_times_under_a_day()
        {
            var result = TelemetryFormat.Ago(System.DateTimeOffset.UtcNow.AddHours(-5));
            Assert.Equal("5 h ago", result);
        }

        [Fact]
        public void Returns_days_for_times_over_a_day()
        {
            var result = TelemetryFormat.Ago(System.DateTimeOffset.UtcNow.AddDays(-3));
            Assert.Equal("3 d ago", result);
        }
    }
}
