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
exports.DashboardPanel = void 0;
const vscode = __importStar(require("vscode"));
const models_1 = require("./models");
const format_1 = require("./format");
class DashboardPanel {
    store;
    static instance;
    panel;
    constructor(store, extensionUri) {
        this.store = store;
        this.panel = vscode.window.createWebviewPanel("intellisightDashboard", "Intellisight Dashboard", vscode.ViewColumn.Beside, { enableScripts: false, retainContextWhenHidden: true });
        this.panel.onDidDispose(() => { DashboardPanel.instance = undefined; });
        store.onDidChange(() => this.update());
        this.update();
    }
    static show(store, extensionUri) {
        if (DashboardPanel.instance) {
            DashboardPanel.instance.panel.reveal();
            DashboardPanel.instance.update();
        }
        else {
            DashboardPanel.instance = new DashboardPanel(store, extensionUri);
        }
    }
    update() {
        this.panel.webview.html = this.getHtml();
    }
    getHtml() {
        const snap = this.store.snapshot;
        const resource = this.store.resource;
        const thresholds = this.store.getThresholds();
        if (!snap || !resource) {
            return html("Intellisight Dashboard", `
                <div class="empty">
                    <h2>Intellisight</h2>
                    <p>No telemetry loaded. Use <strong>Intellisight: Select Application Insights Resource</strong> from the command palette.</p>
                </div>
            `);
        }
        const ov = snap.overview;
        const cfg = vscode.workspace.getConfiguration("intellisight");
        const hours = cfg.get("timeRangeHours", 24);
        const timeLabel = hours < 48 ? `last ${hours} h` : `last ${Math.floor(hours / 24)} d`;
        // Tiles
        const tiles = [
            tile("Requests", ov.requests.toLocaleString(), `avg ${(0, format_1.duration)(ov.avgRequestMs)}, p95 ${(0, format_1.duration)(ov.p95RequestMs)}`),
            tile("Failed Requests", ov.failedRequests.toLocaleString(), ov.requests > 0 ? (0, format_1.percent)((0, models_1.failureRatePercent)(ov.requests, ov.failedRequests)) : "", ov.failedRequests > 0 ? "error" : ""),
            tile("Exceptions", ov.exceptions.toLocaleString(), "", ov.exceptions > 0 ? "error" : ""),
            tile("Dependencies", ov.dependencies.toLocaleString(), ov.failedDependencies > 0 ? `${ov.failedDependencies.toLocaleString()} failed` : ""),
        ];
        // Exceptions table
        const excRows = snap.exceptions.map((e) => `
            <tr>
                <td class="num">${e.count.toLocaleString()}</td>
                <td class="num">${e.affectedUsers.toLocaleString()}</td>
                <td>${esc(e.type ? e.type.split(".").pop() : "Exception")}</td>
                <td>${esc((0, format_1.truncate)(e.message, 120))}</td>
                <td>${esc((0, format_1.truncate)(e.method, 60))}</td>
                <td>${esc(e.operationName || "")}</td>
                <td>${esc((0, format_1.ago)(e.lastSeen))}</td>
            </tr>
        `).join("");
        // Operations table
        const opRows = snap.operations.map((o) => {
            const flag = (0, models_1.isFailing)(o, thresholds) ? '<span class="badge error">Failing</span>'
                : (0, models_1.isSlow)(o, thresholds) ? '<span class="badge warning">Slow</span>'
                    : '<span class="badge ok">OK</span>';
            return `
            <tr>
                <td>${flag}</td>
                <td>${esc(o.name)}</td>
                <td class="num">${o.count.toLocaleString()}</td>
                <td class="num">${o.failedCount.toLocaleString()}</td>
                <td class="num">${(0, format_1.percent)((0, models_1.failureRatePercent)(o.count, o.failedCount))}</td>
                <td class="num">${(0, format_1.duration)(o.avgMs)}</td>
                <td class="num">${(0, format_1.duration)(o.p50Ms)}</td>
                <td class="num">${(0, format_1.duration)(o.p95Ms)}</td>
                <td class="num">${(0, format_1.duration)(o.p99Ms)}</td>
            </tr>`;
        }).join("");
        // Dependencies table
        const depRows = snap.dependencies.map((d) => {
            const flag = (0, models_1.isFailingDep)(d, thresholds) ? '<span class="badge error">Failing</span>'
                : (0, models_1.isSlowDep)(d, thresholds) ? '<span class="badge warning">Slow</span>'
                    : '<span class="badge ok">OK</span>';
            return `
            <tr>
                <td>${flag}</td>
                <td>${esc(d.type)}</td>
                <td>${esc(d.target)}</td>
                <td>${esc((0, format_1.truncate)(d.name, 80))}</td>
                <td class="num">${d.count.toLocaleString()}</td>
                <td class="num">${d.failedCount.toLocaleString()}</td>
                <td class="num">${(0, format_1.percent)((0, models_1.failureRatePercent)(d.count, d.failedCount))}</td>
                <td class="num">${(0, format_1.duration)(d.avgMs)}</td>
                <td class="num">${(0, format_1.duration)(d.p95Ms)}</td>
            </tr>`;
        }).join("");
        // Availability table
        const availRows = snap.availability.map((a) => {
            const avail = (0, models_1.availabilityPercent)(a.total, a.failed);
            const cls = (0, models_1.isUnavailable)(a, thresholds) ? ' class="error"' : "";
            return `
            <tr${cls}>
                <td>${esc(a.testName)}</td>
                <td>${esc(a.location)}</td>
                <td class="num">${(0, format_1.percent)(avail)}</td>
                <td class="num">${a.total.toLocaleString()}</td>
                <td class="num">${a.failed.toLocaleString()}</td>
                <td class="num">${(0, format_1.duration)(a.avgMs)}</td>
                <td>${esc((0, format_1.ago)(a.lastFailure))}</td>
            </tr>`;
        }).join("");
        // Metrics table
        const metricRows = snap.metrics.map((m) => `
            <tr>
                <td>${esc(m.source)}</td>
                <td>${esc(m.name)}</td>
                <td class="num">${m.avg.toFixed(2)}</td>
                <td class="num">${m.min.toFixed(2)}</td>
                <td class="num">${m.max.toFixed(2)}</td>
                <td class="num">${m.samples.toLocaleString()}</td>
            </tr>
        `).join("");
        const warnings = snap.warnings.length > 0
            ? `<div class="warnings">${snap.warnings.map((w) => `<p>⚠ ${esc(w)}</p>`).join("")}</div>`
            : "";
        return html("Intellisight Dashboard", `
            <div class="header">
                <div>
                    <h2>${esc(resource.name)}</h2>
                    <span class="subtitle">${esc(resource.subscriptionName)} • ${esc(resource.resourceGroup)} • ${timeLabel}</span>
                </div>
                <span class="updated">Updated ${(0, format_1.ago)(snap.retrievedAt)}</span>
            </div>

            ${warnings}

            <div class="tiles">${tiles.join("")}</div>

            <div class="tabs">
                <input type="radio" name="tab" id="tab-exc" checked>
                <label for="tab-exc">Exceptions (${snap.exceptions.length})</label>
                <input type="radio" name="tab" id="tab-ops">
                <label for="tab-ops">Operations (${snap.operations.length})</label>
                <input type="radio" name="tab" id="tab-dep">
                <label for="tab-dep">Dependencies (${snap.dependencies.length})</label>
                <input type="radio" name="tab" id="tab-avail">
                <label for="tab-avail">Availability (${snap.availability.length})</label>
                <input type="radio" name="tab" id="tab-met">
                <label for="tab-met">Metrics (${snap.metrics.length})</label>

                <div class="tab-content" id="content-exc">
                    <table>
                        <thead><tr><th>Count</th><th>Users</th><th>Type</th><th>Message</th><th>Method</th><th>Operation</th><th>Last seen</th></tr></thead>
                        <tbody>${excRows || "<tr><td colspan=\"7\" class=\"empty-row\">No exceptions</td></tr>"}</tbody>
                    </table>
                </div>
                <div class="tab-content" id="content-ops">
                    <table>
                        <thead><tr><th>Status</th><th>Operation</th><th>Requests</th><th>Failed</th><th>Failure rate</th><th>Average</th><th>p50</th><th>p95</th><th>p99</th></tr></thead>
                        <tbody>${opRows || "<tr><td colspan=\"9\" class=\"empty-row\">No operations</td></tr>"}</tbody>
                    </table>
                </div>
                <div class="tab-content" id="content-dep">
                    <table>
                        <thead><tr><th>Status</th><th>Type</th><th>Target</th><th>Name</th><th>Calls</th><th>Failed</th><th>Failure rate</th><th>Average</th><th>p95</th></tr></thead>
                        <tbody>${depRows || "<tr><td colspan=\"9\" class=\"empty-row\">No dependencies</td></tr>"}</tbody>
                    </table>
                </div>
                <div class="tab-content" id="content-avail">
                    <table>
                        <thead><tr><th>Test</th><th>Location</th><th>Availability</th><th>Runs</th><th>Failed</th><th>Average</th><th>Last failure</th></tr></thead>
                        <tbody>${availRows || "<tr><td colspan=\"7\" class=\"empty-row\">No availability tests</td></tr>"}</tbody>
                    </table>
                </div>
                <div class="tab-content" id="content-met">
                    <table>
                        <thead><tr><th>Source</th><th>Metric</th><th>Average</th><th>Minimum</th><th>Maximum</th><th>Samples</th></tr></thead>
                        <tbody>${metricRows || "<tr><td colspan=\"6\" class=\"empty-row\">No metrics</td></tr>"}</tbody>
                    </table>
                </div>
            </div>
        `);
    }
}
exports.DashboardPanel = DashboardPanel;
function tile(label, value, detail, severity) {
    const cls = severity ? ` ${severity}` : "";
    return `
        <div class="tile">
            <div class="tile-label">${esc(label)}</div>
            <div class="tile-value${cls}">${esc(value)}</div>
            <div class="tile-detail">${esc(detail)}</div>
        </div>`;
}
function esc(text) {
    return text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
}
function html(title, body) {
    return `<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <title>${esc(title)}</title>
    <style>
        body { font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); color: var(--vscode-foreground); background: var(--vscode-editor-background); margin: 0; padding: 16px; }
        h2 { margin: 0 0 4px 0; font-size: 1.3em; }
        .header { display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 12px; }
        .subtitle { opacity: 0.7; font-size: 0.9em; }
        .updated { opacity: 0.6; font-size: 0.85em; white-space: nowrap; }
        .warnings { background: var(--vscode-inputValidation-warningBackground, #5c3c00); border: 1px solid var(--vscode-inputValidation-warningBorder, #e0a01e); padding: 8px 12px; margin-bottom: 12px; border-radius: 4px; }
        .warnings p { margin: 2px 0; }
        .tiles { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 16px; }
        .tile { min-width: 140px; padding: 10px 14px; border: 1px solid var(--vscode-widget-border, #444); border-radius: 4px; }
        .tile-label { opacity: 0.7; font-size: 0.85em; margin-bottom: 2px; }
        .tile-value { font-size: 1.5em; font-weight: 600; }
        .tile-value.error { color: #e04f5f; }
        .tile-detail { opacity: 0.7; font-size: 0.85em; }
        .tabs { position: relative; }
        .tabs input[type="radio"] { display: none; }
        .tabs label { display: inline-block; padding: 6px 14px; cursor: pointer; border-bottom: 2px solid transparent; opacity: 0.7; font-weight: 600; }
        .tabs input:checked + label { border-bottom-color: var(--vscode-focusBorder); opacity: 1; }
        .tab-content { display: none; margin-top: 8px; overflow-x: auto; }
        #tab-exc:checked ~ #content-exc,
        #tab-ops:checked ~ #content-ops,
        #tab-dep:checked ~ #content-dep,
        #tab-avail:checked ~ #content-avail,
        #tab-met:checked ~ #content-met { display: block; }
        table { width: 100%; border-collapse: collapse; font-size: 0.9em; }
        th { text-align: left; padding: 6px 8px; border-bottom: 1px solid var(--vscode-widget-border, #444); font-weight: 600; white-space: nowrap; }
        td { padding: 4px 8px; border-bottom: 1px solid var(--vscode-widget-border, #333); }
        td.num { text-align: right; font-variant-numeric: tabular-nums; }
        tr.error td { color: #e04f5f; }
        .empty-row { text-align: center; opacity: 0.5; padding: 20px; }
        .empty { text-align: center; padding: 60px 20px; }
        .badge { display: inline-block; padding: 1px 8px; border-radius: 10px; font-size: 0.8em; font-weight: 600; }
        .badge.error { background: rgba(224,79,95,0.2); color: #e04f5f; }
        .badge.warning { background: rgba(224,138,30,0.2); color: #e08a1e; }
        .badge.ok { background: rgba(80,180,80,0.15); color: #50b450; }
    </style>
</head>
<body>${body}</body>
</html>`;
}
//# sourceMappingURL=dashboard.js.map