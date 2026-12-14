import * as vscode from "vscode";
import { TelemetryStore } from "./store";
import {
    isSlow, isFailing, isSlowDep, isFailingDep, isUnavailable,
    failureRatePercent, availabilityPercent,
} from "./models";
import { duration, percent, truncate } from "./format";

export const TELEMETRY_URI_SCHEME = "intellisight";

export class TelemetryDocumentProvider implements vscode.TextDocumentContentProvider {
    private _onDidChange = new vscode.EventEmitter<vscode.Uri>();
    readonly onDidChange = this._onDidChange.event;

    constructor(private readonly store: TelemetryStore) {
        store.onDidChange(() => this._onDidChange.fire(vscode.Uri.parse(`${TELEMETRY_URI_SCHEME}:telemetry`)));
    }

    provideTextDocumentContent(_uri: vscode.Uri): string {
        const snapshot = this.store.snapshot;
        if (!snapshot) {
            return "No telemetry data loaded.\n\nRun \"Intellisight: Select Application Insights Resource\" to connect.";
        }

        const lines: string[] = [
            `Intellisight — ${this.store.resource?.name ?? "Application Insights"} telemetry summary`,
            "=".repeat(72),
            "",
        ];

        if (snapshot.exceptions.length) {
            lines.push(`Exceptions (${snapshot.exceptions.length})`, "-".repeat(40));
            for (const ex of snapshot.exceptions) {
                const shortType = ex.type ? ex.type.split(".").pop() : "Exception";
                lines.push(`  ${ex.count}× ${shortType}: ${truncate(ex.message, 140)}`);
            }
            lines.push("");
        }

        if (snapshot.operations.length) {
            lines.push(`Operations (${snapshot.operations.length})`, "-".repeat(40));
            for (const op of snapshot.operations) {
                lines.push(`  ${op.name}  —  ${op.count.toLocaleString()} reqs, p95 ${duration(op.p95Ms)}, fail ${percent(failureRatePercent(op.count, op.failedCount))}`);
            }
            lines.push("");
        }

        if (snapshot.dependencies.length) {
            lines.push(`Dependencies (${snapshot.dependencies.length})`, "-".repeat(40));
            for (const dep of snapshot.dependencies) {
                const label = `${dep.type ? dep.type + ": " : ""}${truncate(dep.name, 80)}`;
                lines.push(`  ${label}  —  ${dep.count.toLocaleString()} calls, p95 ${duration(dep.p95Ms)}, fail ${percent(failureRatePercent(dep.count, dep.failedCount))}`);
            }
            lines.push("");
        }

        if (snapshot.availability.length) {
            lines.push(`Availability (${snapshot.availability.length})`, "-".repeat(40));
            for (const a of snapshot.availability) {
                lines.push(`  ${a.testName} (${a.location})  —  ${percent(availabilityPercent(a.total, a.failed))} available`);
            }
            lines.push("");
        }

        return lines.join("\n");
    }

    dispose(): void {
        this._onDidChange.dispose();
    }
}

export class IntellisightDiagnostics {
    private readonly collection: vscode.DiagnosticCollection;
    private fileIndex: Map<string, vscode.Uri> | null = null;
    private fileWatcher: vscode.FileSystemWatcher | null = null;

    constructor(private readonly store: TelemetryStore) {
        this.collection = vscode.languages.createDiagnosticCollection("intellisight");
        store.onDidChange(() => this.update());

        this.fileWatcher = vscode.workspace.createFileSystemWatcher("**/*.cs");
        this.fileWatcher.onDidCreate(() => { this.fileIndex = null; });
        this.fileWatcher.onDidDelete(() => { this.fileIndex = null; });
    }

    private async buildFileIndex(): Promise<Map<string, vscode.Uri>> {
        if (this.fileIndex) return this.fileIndex;
        const index = new Map<string, vscode.Uri>();
        const files = await vscode.workspace.findFiles("**/*.cs", "**/obj/**");
        for (const uri of files) {
            const basename = uri.path.split("/").pop()?.toLowerCase();
            if (basename && !index.has(basename)) {
                index.set(basename, uri);
            }
        }
        this.fileIndex = index;
        return index;
    }

    private resolveFileUri(serverPath: string, index: Map<string, vscode.Uri>): vscode.Uri | null {
        if (!serverPath) return null;
        const sep = serverPath.includes("\\") ? "\\" : "/";
        const basename = serverPath.split(sep).pop()?.toLowerCase();
        if (!basename) return null;
        return index.get(basename) ?? null;
    }

    async update(): Promise<void> {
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
        const index = await this.buildFileIndex();

        const byUri = new Map<string, { uri: vscode.Uri; items: vscode.Diagnostic[] }>();
        const fallbackUri = vscode.Uri.parse(`${TELEMETRY_URI_SCHEME}:telemetry`);
        let count = 0;

        function addDiag(uri: vscode.Uri, diag: vscode.Diagnostic): boolean {
            if (count >= maxItems) return false;
            const key = uri.toString();
            let entry = byUri.get(key);
            if (!entry) {
                entry = { uri, items: [] };
                byUri.set(key, entry);
            }
            entry.items.push(diag);
            count++;
            return true;
        }

        for (const ex of snapshot.exceptions) {
            let targetUri: vscode.Uri = fallbackUri;
            let line = 0;

            for (const frame of ex.frames) {
                if (!frame.fileName || frame.line <= 0) continue;
                const resolved = this.resolveFileUri(frame.fileName, index);
                if (resolved) {
                    targetUri = resolved;
                    line = frame.line - 1;
                    break;
                }
            }

            const range = new vscode.Range(line, 0, line, 0);
            const shortType = ex.type ? ex.type.split(".").pop() : "Exception";
            const d = new vscode.Diagnostic(
                range,
                `${ex.count}× ${shortType}: ${truncate(ex.message, 140)}`,
                vscode.DiagnosticSeverity.Error,
            );
            d.source = "Intellisight";
            d.code = "exception";
            if (!addDiag(targetUri, d)) break;
        }

        for (const op of snapshot.operations) {
            if (isFailing(op, thresholds)) {
                const d = new vscode.Diagnostic(
                    new vscode.Range(0, 0, 0, 0),
                    `Requests failing: ${op.name} — ${percent(failureRatePercent(op.count, op.failedCount))} of ${op.count.toLocaleString()} requests`,
                    vscode.DiagnosticSeverity.Error,
                );
                d.source = "Intellisight";
                d.code = "failed-request";
                if (!addDiag(fallbackUri, d)) break;
            }
            if (isSlow(op, thresholds)) {
                const d = new vscode.Diagnostic(
                    new vscode.Range(0, 0, 0, 0),
                    `Requests slow: ${op.name} — p95 ${duration(op.p95Ms)}, avg ${duration(op.avgMs)}`,
                    vscode.DiagnosticSeverity.Warning,
                );
                d.source = "Intellisight";
                d.code = "slow-request";
                if (!addDiag(fallbackUri, d)) break;
            }
        }

        for (const dep of snapshot.dependencies) {
            const label = `${dep.type ? dep.type + ": " : ""}${truncate(dep.name, 80)}${dep.target ? " @ " + dep.target : ""}`;
            if (isFailingDep(dep, thresholds)) {
                const d = new vscode.Diagnostic(
                    new vscode.Range(0, 0, 0, 0),
                    `Dependency failing: ${label} — ${percent(failureRatePercent(dep.count, dep.failedCount))} of ${dep.count.toLocaleString()} calls`,
                    vscode.DiagnosticSeverity.Warning,
                );
                d.source = "Intellisight";
                d.code = "failed-dependency";
                if (!addDiag(fallbackUri, d)) break;
            } else if (isSlowDep(dep, thresholds)) {
                const d = new vscode.Diagnostic(
                    new vscode.Range(0, 0, 0, 0),
                    `Dependency slow: ${label} — p95 ${duration(dep.p95Ms)}, avg ${duration(dep.avgMs)}`,
                    vscode.DiagnosticSeverity.Information,
                );
                d.source = "Intellisight";
                d.code = "slow-dependency";
                if (!addDiag(fallbackUri, d)) break;
            }
        }

        for (const a of snapshot.availability) {
            if (isUnavailable(a, thresholds)) {
                const d = new vscode.Diagnostic(
                    new vscode.Range(0, 0, 0, 0),
                    `Availability failing: ${a.testName} (${a.location}) — ${percent(availabilityPercent(a.total, a.failed))} available, ${a.failed} of ${a.total} runs failed`,
                    vscode.DiagnosticSeverity.Error,
                );
                d.source = "Intellisight";
                d.code = "availability";
                if (!addDiag(fallbackUri, d)) break;
            }
        }

        this.collection.clear();
        for (const entry of byUri.values()) {
            this.collection.set(entry.uri, entry.items);
        }
    }

    dispose(): void {
        this.fileWatcher?.dispose();
        this.collection.dispose();
    }
}
