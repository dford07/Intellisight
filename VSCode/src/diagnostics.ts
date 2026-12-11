import * as vscode from "vscode";
import { TelemetryStore } from "./store";
import {
    isSlow, isFailing, isSlowDep, isFailingDep, isUnavailable,
    failureRatePercent, availabilityPercent,
} from "./models";
import { duration, percent, truncate } from "./format";

export class IntellisightDiagnostics {
    private readonly collection: vscode.DiagnosticCollection;

    constructor(private readonly store: TelemetryStore) {
        this.collection = vscode.languages.createDiagnosticCollection("intellisight");
        store.onDidChange(() => this.update());
    }

    update(): void {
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
        const diagnostics: vscode.Diagnostic[] = [];
        const dummyRange = new vscode.Range(0, 0, 0, 0);

        for (const ex of snapshot.exceptions) {
            if (diagnostics.length >= maxItems) break;
            const shortType = ex.type ? ex.type.split(".").pop() : "Exception";
            const d = new vscode.Diagnostic(
                dummyRange,
                `${ex.count}× ${shortType}: ${truncate(ex.message, 140)}`,
                vscode.DiagnosticSeverity.Error,
            );
            d.source = "Intellisight";
            d.code = "exception";
            diagnostics.push(d);
        }

        for (const op of snapshot.operations) {
            if (diagnostics.length >= maxItems) break;
            if (isFailing(op, thresholds)) {
                const d = new vscode.Diagnostic(
                    dummyRange,
                    `Requests failing: ${op.name} — ${percent(failureRatePercent(op.count, op.failedCount))} of ${op.count.toLocaleString()} requests`,
                    vscode.DiagnosticSeverity.Error,
                );
                d.source = "Intellisight";
                d.code = "failed-request";
                diagnostics.push(d);
            }
            if (isSlow(op, thresholds)) {
                const d = new vscode.Diagnostic(
                    dummyRange,
                    `Requests slow: ${op.name} — p95 ${duration(op.p95Ms)}, avg ${duration(op.avgMs)}`,
                    vscode.DiagnosticSeverity.Warning,
                );
                d.source = "Intellisight";
                d.code = "slow-request";
                diagnostics.push(d);
            }
        }

        for (const dep of snapshot.dependencies) {
            if (diagnostics.length >= maxItems) break;
            const label = `${dep.type ? dep.type + ": " : ""}${truncate(dep.name, 80)}${dep.target ? " @ " + dep.target : ""}`;
            if (isFailingDep(dep, thresholds)) {
                const d = new vscode.Diagnostic(
                    dummyRange,
                    `Dependency failing: ${label} — ${percent(failureRatePercent(dep.count, dep.failedCount))} of ${dep.count.toLocaleString()} calls`,
                    vscode.DiagnosticSeverity.Warning,
                );
                d.source = "Intellisight";
                d.code = "failed-dependency";
                diagnostics.push(d);
            } else if (isSlowDep(dep, thresholds)) {
                const d = new vscode.Diagnostic(
                    dummyRange,
                    `Dependency slow: ${label} — p95 ${duration(dep.p95Ms)}, avg ${duration(dep.avgMs)}`,
                    vscode.DiagnosticSeverity.Information,
                );
                d.source = "Intellisight";
                d.code = "slow-dependency";
                diagnostics.push(d);
            }
        }

        for (const a of snapshot.availability) {
            if (diagnostics.length >= maxItems) break;
            if (isUnavailable(a, thresholds)) {
                const d = new vscode.Diagnostic(
                    dummyRange,
                    `Availability failing: ${a.testName} (${a.location}) — ${percent(availabilityPercent(a.total, a.failed))} available, ${a.failed} of ${a.total} runs failed`,
                    vscode.DiagnosticSeverity.Error,
                );
                d.source = "Intellisight";
                d.code = "availability";
                diagnostics.push(d);
            }
        }

        // Use a virtual URI so diagnostics appear under "Intellisight" in Problems
        const uri = vscode.Uri.parse("intellisight:telemetry");
        this.collection.set(uri, diagnostics);
    }

    dispose(): void {
        this.collection.dispose();
    }
}
