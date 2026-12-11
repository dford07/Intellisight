"use strict";
var __createBinding = (this && this.__createBinding) || (Object.create ? (function(o, m, k, k2) {
    if (k2 === undefined) k2 = k;
    var desc = Object.getOwnPropertyDescriptor(m, k);
    if (!desc || ("get" in desc ? !m.__esModule : desc.writable || desc.configurable)) {
      desc = { enumerable: true, get: function() { return m[k]; } };
    }
    Object.defineProperty(o, k2, desc);
}) : (function(o, m, k, k2) {
    if (k2 === undefined) k2 = k;
    o[k2] = m[k];
}));
var __setModuleDefault = (this && this.__setModuleDefault) || (Object.create ? (function(o, v) {
    Object.defineProperty(o, "default", { enumerable: true, value: v });
}) : function(o, v) {
    o["default"] = v;
});
var __importStar = (this && this.__importStar) || (function () {
    var ownKeys = function(o) {
        ownKeys = Object.getOwnPropertyNames || function (o) {
            var ar = [];
            for (var k in o) if (Object.prototype.hasOwnProperty.call(o, k)) ar[ar.length] = k;
            return ar;
        };
        return ownKeys(o);
    };
    return function (mod) {
        if (mod && mod.__esModule) return mod;
        var result = {};
        if (mod != null) for (var k = ownKeys(mod), i = 0; i < k.length; i++) if (k[i] !== "default") __createBinding(result, mod, k[i]);
        __setModuleDefault(result, mod);
        return result;
    };
})();
Object.defineProperty(exports, "__esModule", { value: true });
exports.TelemetryStore = void 0;
const vscode = __importStar(require("vscode"));
const appInsightsClient_1 = require("./appInsightsClient");
class TelemetryStore {
    _snapshot = null;
    _resource = null;
    _refreshTimer = null;
    _version = 0;
    _onDidChange = new vscode.EventEmitter();
    onDidChange = this._onDidChange.event;
    get snapshot() { return this._snapshot; }
    get resource() { return this._resource; }
    get version() { return this._version; }
    get hasData() { return this._snapshot !== null; }
    getThresholds() {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        return {
            slowRequestP95Ms: cfg.get("thresholds.slowRequestP95Ms", 1000),
            slowDependencyP95Ms: cfg.get("thresholds.slowDependencyP95Ms", 1000),
            failureRatePercent: cfg.get("thresholds.failureRatePercent", 5),
            availabilityPercent: cfg.get("thresholds.availabilityPercent", 99),
            minimumSamples: cfg.get("thresholds.minimumSamples", 5),
        };
    }
    async selectResource() {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        const tenantId = cfg.get("tenantId") || undefined;
        const resources = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: "Intellisight: Loading resources..." }, () => (0, appInsightsClient_1.listAppInsightsResources)(tenantId));
        if (resources.length === 0) {
            vscode.window.showWarningMessage("No Application Insights resources found. Check your Azure CLI login (az login).");
            return false;
        }
        const picked = await vscode.window.showQuickPick(resources.map((r) => ({
            label: r.name,
            description: r.subscriptionName,
            detail: `${r.resourceGroup} • ${r.location}`,
            resource: r,
        })), { placeHolder: "Select an Application Insights resource" });
        if (!picked)
            return false;
        this._resource = picked.resource;
        await this.refresh();
        this.startAutoRefresh();
        return true;
    }
    async refresh() {
        if (!this._resource)
            return;
        const cfg = vscode.workspace.getConfiguration("intellisight");
        const timeRangeHours = cfg.get("timeRangeHours", 24);
        const tenantId = cfg.get("tenantId") || undefined;
        try {
            this._snapshot = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: "Intellisight: Fetching telemetry..." }, () => (0, appInsightsClient_1.getSnapshot)(this._resource, timeRangeHours, tenantId));
            this._version++;
            this._onDidChange.fire();
            if (this._snapshot.warnings.length > 0) {
                vscode.window.showWarningMessage(`Intellisight: ${this._snapshot.warnings.length} query warning(s). Check the dashboard for details.`);
            }
        }
        catch (e) {
            vscode.window.showErrorMessage(`Intellisight: ${e.message}`);
        }
    }
    startAutoRefresh() {
        this.stopAutoRefresh();
        const cfg = vscode.workspace.getConfiguration("intellisight");
        const minutes = cfg.get("autoRefreshMinutes", 5);
        this._refreshTimer = setInterval(() => this.refresh(), minutes * 60 * 1000);
    }
    stopAutoRefresh() {
        if (this._refreshTimer) {
            clearInterval(this._refreshTimer);
            this._refreshTimer = null;
        }
    }
    dispose() {
        this.stopAutoRefresh();
        this._onDidChange.dispose();
    }
}
exports.TelemetryStore = TelemetryStore;
//# sourceMappingURL=store.js.map