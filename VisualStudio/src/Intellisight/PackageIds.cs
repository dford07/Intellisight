using System;

namespace Intellisight
{
    // These values must match the Symbols section of TracerPackage.vsct.
    internal static class PackageGuids
    {
        public const string PackageString = "6f1c7a52-3b0e-4d6a-9c1f-2a8e5b7d4c10";
        public const string CmdSetString = "9d2b6e14-7a3c-4f58-b1e0-5c4a8f2d7e31";
        public const string ToolWindowString = "3a7e9c41-5d2f-4b86-a0c3-8e1f6b4d2a57";
        public const string ErrorListProviderString = "c4e81f36-2b7a-4d95-8f0e-1a6c3d5b9e72";

        public static readonly Guid CmdSet = new Guid(CmdSetString);
    }

    internal static class PackageIds
    {
        public const int ShowDashboard = 0x0100;
        public const int SelectResource = 0x0101;
        public const int Refresh = 0x0102;
    }
}
