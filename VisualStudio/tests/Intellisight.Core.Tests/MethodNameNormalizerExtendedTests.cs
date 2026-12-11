using Intellisight.Core.Mapping;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class MethodNameNormalizerExtendedTests
    {
        [Fact]
        public void Strips_at_prefix_from_stack_trace_lines()
        {
            Assert.Equal("MyApp.Svc.Run", MethodNameNormalizer.Normalize("at MyApp.Svc.Run"));
        }

        [Fact]
        public void Strips_at_prefix_with_extra_whitespace()
        {
            Assert.Equal("MyApp.Svc.Run", MethodNameNormalizer.Normalize("  at  MyApp.Svc.Run  "));
        }

        [Fact]
        public void Normalizes_static_constructor()
        {
            Assert.Equal("MyApp.Config..cctor", MethodNameNormalizer.Normalize("MyApp.Config..cctor"));
        }

        [Fact]
        public void Returns_null_for_whitespace_only()
        {
            Assert.Null(MethodNameNormalizer.Normalize("   "));
        }

        [Fact]
        public void Returns_null_for_just_parentheses()
        {
            Assert.Null(MethodNameNormalizer.Normalize("()"));
        }

        [Fact]
        public void Returns_null_when_last_dot_is_at_start()
        {
            Assert.Null(MethodNameNormalizer.Normalize(".Method"));
        }

        [Fact]
        public void Returns_null_when_last_dot_is_at_end()
        {
            Assert.Null(MethodNameNormalizer.Normalize("MyApp."));
        }

        [Theory]
        [InlineData("MyApp.Repo<TEntity>.Get", "MyApp.Repo.Get")]
        [InlineData("MyApp.Dict<TKey, TValue>.Add", "MyApp.Dict.Add")]
        public void Strips_generic_type_arguments_in_angle_brackets(string raw, string expected)
        {
            Assert.Equal(expected, MethodNameNormalizer.Normalize(raw));
        }

        [Fact]
        public void Handles_deeply_nested_compiler_generated_names()
        {
            var raw = "MyApp.Outer+Inner+<>c__DisplayClass2_0+<<Process>b__0>d.MoveNext";
            Assert.Equal("MyApp.Outer.Inner.Process", MethodNameNormalizer.Normalize(raw));
        }
    }

    public class MethodNameNormalizerFromSourceExtendedTests
    {
        [Fact]
        public void Null_namespace_uses_types_only()
        {
            var result = MethodNameNormalizer.FromSource(null, new[] { "MyClass" }, "Run");
            Assert.Equal("MyClass.Run", result);
        }

        [Fact]
        public void Empty_namespace_uses_types_only()
        {
            var result = MethodNameNormalizer.FromSource("", new[] { "MyClass" }, "Run");
            Assert.Equal("MyClass.Run", result);
        }

        [Fact]
        public void Null_containing_types_uses_namespace_only()
        {
            var result = MethodNameNormalizer.FromSource("MyApp", null, "Run");
            Assert.Equal("MyApp.Run", result);
        }

        [Fact]
        public void Empty_containing_types_uses_namespace_only()
        {
            var result = MethodNameNormalizer.FromSource("MyApp", new string[0], "Run");
            Assert.Equal("MyApp.Run", result);
        }

        [Fact]
        public void No_namespace_no_types_returns_member_name_alone()
        {
            var result = MethodNameNormalizer.FromSource(null, null, "Run");
            Assert.Equal("Run", result);
        }

        [Fact]
        public void Nested_types_are_joined_with_dots()
        {
            var result = MethodNameNormalizer.FromSource("MyApp", new[] { "Outer", "Inner" }, "Run");
            Assert.Equal("MyApp.Outer.Inner.Run", result);
        }
    }
}
