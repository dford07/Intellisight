import * as vscode from "vscode";
import { TelemetryStore } from "./store";
import { IntellisightCodeLensProvider } from "./codeLens";
import { IntellisightDiagnostics, TelemetryDocumentProvider, TELEMETRY_URI_SCHEME } from "./diagnostics";
import { DashboardPanel } from "./dashboard";

let store: TelemetryStore;

export function activate(context: vscode.ExtensionContext): void {
    store = new TelemetryStore();

    const codeLens = new IntellisightCodeLensProvider(store);
    const diagnostics = new IntellisightDiagnostics(store);
    const docProvider = new TelemetryDocumentProvider(store);

    context.subscriptions.push(
        store,
        codeLens,
        diagnostics,
        docProvider,
        vscode.workspace.registerTextDocumentContentProvider(TELEMETRY_URI_SCHEME, docProvider),
        vscode.languages.registerCodeLensProvider({ language: "csharp" }, codeLens),
        vscode.commands.registerCommand("intellisight.selectResource", () => store.selectResource()),
        vscode.commands.registerCommand("intellisight.refresh", () => store.refresh()),
        vscode.commands.registerCommand("intellisight.showDashboard", () => DashboardPanel.show(store, context.extensionUri)),
    );

    // Show a hint on first activation
    if (!store.hasData) {
        const statusItem = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 0);
        statusItem.text = "$(pulse) Intellisight";
        statusItem.tooltip = "Click to connect to Application Insights";
        statusItem.command = "intellisight.selectResource";
        statusItem.show();
        context.subscriptions.push(statusItem);

        store.onDidChange(() => {
            if (store.hasData) {
                statusItem.text = `$(pulse) ${store.resource?.name ?? "Intellisight"}`;
                statusItem.tooltip = "Click to change resource";
            }
        });
    }
}

export function deactivate(): void {
    store?.dispose();
}
