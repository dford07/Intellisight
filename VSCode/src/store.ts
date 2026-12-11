import * as vscode from "vscode";
import { AppInsightsResource, TelemetrySnapshot, TracerThresholds, defaultThresholds } from "./models";
import { getSnapshot, listAppInsightsResources } from "./appInsightsClient";

export class TelemetryStore {
    private _snapshot: TelemetrySnapshot | null = null;
    private _resource: AppInsightsResource | null = null;
    private _refreshTimer: NodeJS.Timeout | null = null;
    private _version = 0;

    private readonly _onDidChange = new vscode.EventEmitter<void>();
    readonly onDidChange = this._onDidChange.event;

    get snapshot(): TelemetrySnapshot | null { return this._snapshot; }
    get resource(): AppInsightsResource | null { return this._resource; }
    get version(): number { return this._version; }
    get hasData(): boolean { return this._snapshot !== null; }

    getThresholds(): TracerThresholds {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        return {
            slowRequestP95Ms: cfg.get("thresholds.slowRequestP95Ms", 1000),
            slowDependencyP95Ms: cfg.get("thresholds.slowDependencyP95Ms", 1000),
            failureRatePercent: cfg.get("thresholds.failureRatePercent", 5),
            availabilityPercent: cfg.get("thresholds.availabilityPercent", 99),
            minimumSamples: cfg.get("thresholds.minimumSamples", 5),
        };
    }

    async selectResource(): Promise<boolean> {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        const tenantId = cfg.get<string>("tenantId") || undefined;

        const resources = await vscode.window.withProgress(
            { location: vscode.ProgressLocation.Notification, title: "Intellisight: Loading resources..." },
            () => listAppInsightsResources(tenantId),
        );

        if (resources.length === 0) {
            vscode.window.showWarningMessage("No Application Insights resources found. Check your Azure CLI login (az login).");
            return false;
        }

        const picked = await vscode.window.showQuickPick(
            resources.map((r) => ({
                label: r.name,
                description: r.subscriptionName,
                detail: `${r.resourceGroup} • ${r.location}`,
                resource: r,
            })),
            { placeHolder: "Select an Application Insights resource" },
        );

        if (!picked) return false;
        this._resource = picked.resource;
        await this.refresh();
        this.startAutoRefresh();
        return true;
    }

    async refresh(): Promise<void> {
        if (!this._resource) return;

        const cfg = vscode.workspace.getConfiguration("intellisight");
        const timeRangeHours = cfg.get("timeRangeHours", 24);
        const tenantId = cfg.get<string>("tenantId") || undefined;

        try {
            this._snapshot = await vscode.window.withProgress(
                { location: vscode.ProgressLocation.Notification, title: "Intellisight: Fetching telemetry..." },
                () => getSnapshot(this._resource!, timeRangeHours, tenantId),
            );
            this._version++;
            this._onDidChange.fire();

            if (this._snapshot.warnings.length > 0) {
                vscode.window.showWarningMessage(`Intellisight: ${this._snapshot.warnings.length} query warning(s). Check the dashboard for details.`);
            }
        } catch (e: any) {
            vscode.window.showErrorMessage(`Intellisight: ${e.message}`);
        }
    }

    startAutoRefresh(): void {
        this.stopAutoRefresh();
        const cfg = vscode.workspace.getConfiguration("intellisight");
        const minutes = cfg.get("autoRefreshMinutes", 5);
        this._refreshTimer = setInterval(() => this.refresh(), minutes * 60 * 1000);
    }

    stopAutoRefresh(): void {
        if (this._refreshTimer) {
            clearInterval(this._refreshTimer);
            this._refreshTimer = null;
        }
    }

    dispose(): void {
        this.stopAutoRefresh();
        this._onDidChange.dispose();
    }
}
