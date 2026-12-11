using System.Collections.Generic;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Xunit;

namespace Intellisight.Core.Tests
{
    public class ExceptionLocatorTests
    {
        [Fact]
        public void Resolve_uses_method_column_as_primary_key()
        {
            var issue = new ExceptionIssue
            {
                Method = "MyApp.Services.OrderService.GetOrder",
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Data.Repo.Find", FileName = "Repo.cs", Line = 10 },
                },
            };
            ExceptionLocator.Resolve(issue);
            Assert.Equal("MyApp.Services.OrderService.GetOrder", issue.PrimaryMethodKey);
        }

        [Fact]
        public void Resolve_falls_back_to_first_frame_when_method_is_null()
        {
            var issue = new ExceptionIssue
            {
                Method = null,
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Data.Repo.Find", FileName = "Repo.cs", Line = 10 },
                },
            };
            ExceptionLocator.Resolve(issue);
            Assert.Equal("MyApp.Data.Repo.Find", issue.PrimaryMethodKey);
        }

        [Fact]
        public void Resolve_falls_back_to_first_frame_when_method_cannot_be_normalized()
        {
            var issue = new ExceptionIssue
            {
                Method = "NoDots",
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Data.Repo.Find", FileName = "Repo.cs", Line = 10 },
                },
            };
            ExceptionLocator.Resolve(issue);
            Assert.Equal("MyApp.Data.Repo.Find", issue.PrimaryMethodKey);
        }

        [Fact]
        public void Resolve_sets_null_key_when_no_method_and_no_frames()
        {
            var issue = new ExceptionIssue { Method = null };
            ExceptionLocator.Resolve(issue);
            Assert.Null(issue.PrimaryMethodKey);
        }

        [Fact]
        public void Resolve_populates_file_and_line_from_matching_frame()
        {
            var issue = new ExceptionIssue
            {
                Method = "MyApp.Services.OrderService.Get",
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Services.OrderService.Get", FileName = "OrderService.cs", Line = 42 },
                },
            };
            ExceptionLocator.Resolve(issue);
            Assert.Equal("OrderService.cs", issue.PrimaryFileName);
            Assert.Equal(42, issue.PrimaryLine);
        }

        [Fact]
        public void Resolve_does_not_populate_file_when_no_matching_frame()
        {
            var issue = new ExceptionIssue
            {
                Method = "MyApp.Services.OrderService.Get",
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Other.Something", FileName = "Other.cs", Line = 1 },
                },
            };
            ExceptionLocator.Resolve(issue);
            Assert.Null(issue.PrimaryFileName);
            Assert.Equal(0, issue.PrimaryLine);
        }

        [Fact]
        public void FindFrame_returns_null_for_null_key()
        {
            var issue = new ExceptionIssue
            {
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "A.B.C", FileName = "C.cs", Line = 1 },
                },
            };
            Assert.Null(ExceptionLocator.FindFrame(issue, null));
        }

        [Fact]
        public void FindFrame_skips_frames_with_no_line_number()
        {
            var issue = new ExceptionIssue
            {
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Svc.Run", FileName = "Svc.cs", Line = 0 },
                    new StackFrameInfo { Method = "MyApp.Svc.Run", FileName = "Svc.cs", Line = 10 },
                },
            };
            var frame = ExceptionLocator.FindFrame(issue, "MyApp.Svc.Run");
            Assert.Equal(10, frame.Line);
        }

        [Fact]
        public void FindFrame_skips_frames_with_no_filename()
        {
            var issue = new ExceptionIssue
            {
                Frames = new List<StackFrameInfo>
                {
                    new StackFrameInfo { Method = "MyApp.Svc.Run", FileName = null, Line = 5 },
                    new StackFrameInfo { Method = "MyApp.Svc.Run", FileName = "Svc.cs", Line = 10 },
                },
            };
            var frame = ExceptionLocator.FindFrame(issue, "MyApp.Svc.Run");
            Assert.Equal(10, frame.Line);
        }
    }
}
