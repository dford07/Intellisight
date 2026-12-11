using Intellisight.Services;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Shell;
using System.Runtime.InteropServices;

namespace Intellisight.UI
{
    [Guid(PackageGuids.ToolWindowString)]
    public sealed class TracerToolWindow : ToolWindowPane
    {
        public TracerToolWindow() : base(null)
        {
            Caption = "Application Insights Tracer";

            var componentModel = (IComponentModel)Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(SComponentModel));
            var store = componentModel.GetService<TracerStore>();
            Content = new TracerToolWindowControl(store);
        }
    }
}
