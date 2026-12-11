using System.Collections.Generic;

namespace Intellisight.Contracts
{
    // These types are shared by the CodeLens provider (which runs in a separate ServiceHub
    // process) and the extension (which runs inside Visual Studio and references this assembly).
    // The two sides exchange them as JSON over Visual Studio's CodeLens callback channel.

    /// <summary>Names of the callback methods the CodeLens provider invokes inside Visual Studio.</summary>
    public static class CodeLensCallbacks
    {
        public const string ShouldShow = "ShouldShow";
        public const string GetDataVersion = "GetDataVersion";
        public const string GetMethodData = "GetMethodData";
    }

    public sealed class CodeLensMethodData
    {
        public bool HasData { get; set; }
        public string Description { get; set; }
        public string Tooltip { get; set; }
        public List<CodeLensDetailRow> Rows { get; set; } = new List<CodeLensDetailRow>();
    }

    public sealed class CodeLensDetailRow
    {
        public string Kind { get; set; }
        public string Summary { get; set; }
        public string Count { get; set; }
        public string LastSeen { get; set; }
    }
}
