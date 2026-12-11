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
exports.IntellisightDiagnostics = void 0;
const vscode = __importStar(require("vscode"));
const models_1 = require("./models");
const format_1 = require("./format");
class IntellisightDiagnostics {
    store;
    collection;
    constructor(store) {
        this.store = store;
        this.collection = vscode.languages.createDiagnosticCollection("intellisight");
        store.onDidChange(() => this.update());
    }
    update() {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        if (!cfg.get("showDiagnostics", true)) {
            this.collection.clear();
            return;
        }
        const snapshot = this.store.snapshot;
        if (!snapshot) {
            this.collection.clear();
            return;
        }
        const thresholds = this.store.getThresholds();
        const maxItems = cfg.get("maxDiagnostics", 50);
        const diagnostics = [];
        const dummyRange = new vscode.Range(0, 0, 0, 0);
        for (const ex of snapshot.exceptions) {
            if (diagnostics.length >= maxItems)
                break;
            const shortType = ex.type ? ex.type.split(".").pop() : "Exception";
            const d = new vscode.Diagnostic(dummyRange, `${ex.count}× ${shortType}: ${(0, format_1.truncate)(ex.message, 140)}`, vscode.DiagnosticSeverity.Error);
            d.source = "Intellisight";
            d.code = "exception";
            diagnostics.push(d);
        }
        for (const op of snapshot.operations) {
            if (diagnostics.length >= maxItems)
                break;
            if ((0, models_1.isFailing)(op, thresholds)) {
                const d = new vscode.Diagnostic(dummyRange, `Requests failing: ${op.name} — ${(0, format_1.percent)((0, models_1.failureRatePercent)(op.count, op.failedCount))} of ${op.count.toLocaleString()} requests`, vscode.DiagnosticSeverity.Error);
                d.source = "Intellisight";
                d.code = "failed-request";
                diagnostics.push(d);
            }
            if ((0, models_1.isSlow)(op, thresholds)) {
                const d = new vscode.Diagnostic(dummyRange, `Requests slow: ${op.name} — p95 ${(0, format_1.duration)(op.p95Ms)}, avg ${(0, format_1.duration)(op.avgMs)}`, vscode.DiagnosticSeverity.Warning);
                d.source = "Intellisight";
                d.code = "slow-request";
                diagnostics.push(d);
            }
        }
        for (const dep of snapshot.dependencies) {
            if (diagnostics.length >= maxItems)
                break;
            const label = `${dep.type ? dep.type + ": " : ""}${(0, format_1.truncate)(dep.name, 80)}${dep.target ? " @ " + dep.target : ""}`;
            if ((0, models_1.isFailingDep)(dep, thresholds)) {
                const d = new vscode.Diagnostic(dummyRange, `Dependency failing: ${label} — ${(0, format_1.percent)((0, models_1.failureRatePercent)(dep.count, dep.failedCount))} of ${dep.count.toLocaleString()} calls`, vscode.DiagnosticSeverity.Warning);
                d.source = "Intellisight";
                d.code = "failed-dependency";
                diagnostics.push(d);
            }
            else if ((0, models_1.isSlowDep)(dep, thresholds)) {
                const d = new vscode.Diagnostic(dummyRange, `Dependency slow: ${label} — p95 ${(0, format_1.duration)(dep.p95Ms)}, avg ${(0, format_1.duration)(dep.avgMs)}`, vscode.DiagnosticSeverity.Information);
                d.source = "Intellisight";
                d.code = "slow-dependency";
                diagnostics.push(d);
            }
        }
        for (const a of snapshot.availability) {
            if (diagnostics.length >= maxItems)
                break;
            if ((0, models_1.isUnavailable)(a, thresholds)) {
                const d = new vscode.Diagnostic(dummyRange, `Availability failing: ${a.testName} (${a.location}) — ${(0, format_1.percent)((0, models_1.availabilityPercent)(a.total, a.failed))} available, ${a.failed} of ${a.total} runs failed`, vscode.DiagnosticSeverity.Error);
                d.source = "Intellisight";
                d.code = "availability";
                diagnostics.push(d);
            }
        }
        // Use a virtual URI so diagnostics appear under "Intellisight" in Problems
        const uri = vscode.Uri.parse("intellisight:telemetry");
        this.collection.set(uri, diagnostics);
    }
    dispose() {
        this.collection.dispose();
    }
}
exports.IntellisightDiagnostics = IntellisightDiagnostics;
//# sourceMappingURL=diagnostics.js.map