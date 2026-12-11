import * as vscode from "vscode";
import { TelemetryStore } from "./store";
import { isSlow, isFailing, failureRatePercent } from "./models";
import { duration, percent } from "./format";

export class IntellisightCodeLensProvider implements vscode.CodeLensProvider {
    private readonly _onDidChange = new vscode.EventEmitter<void>();
    readonly onDidChangeCodeLenses = this._onDidChange.event;

    constructor(private readonly store: TelemetryStore) {
        store.onDidChange(() => this._onDidChange.fire());
    }

    provideCodeLenses(document: vscode.TextDocument): vscode.CodeLens[] {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        if (!cfg.get("showCodeLens", true)) return [];

        const snapshot = this.store.snapshot;
        if (!snapshot) return [];

        const lenses: vscode.CodeLens[] = [];
        const text = document.getText();
        const thresholds = this.store.getThresholds();

        for (const exception of snapshot.exceptions) {
            if (!exception.method) continue;
            const methodName = extractMethodName(exception.method);
            if (!methodName) continue;

            const pos = findMethodInDocument(text, methodName);
            if (pos < 0) continue;

            const line = document.positionAt(pos).line;
            const range = new vscode.Range(line, 0, line, 0);
            const shortType = exception.type ? exception.type.split(".").pop() : "Exception";
            lenses.push(new vscode.CodeLens(range, {
                title: `$(warning) ${exception.count}× ${shortType}`,
                command: "intellisight.showDashboard",
                tooltip: `${exception.count}× ${shortType}: ${exception.message?.substring(0, 100) ?? ""}`,
            }));
        }

        for (const op of snapshot.operations) {
            if (!op.name) continue;

            const actionName = extractActionFromRoute(op.name);
            if (!actionName) continue;

            const pos = findMethodInDocument(text, actionName);
            if (pos < 0) continue;

            const line = document.positionAt(pos).line;
            const range = new vscode.Range(line, 0, line, 0);

            const parts: string[] = [];
            parts.push(`${op.count.toLocaleString()} reqs`);
            if (isFailing(op, thresholds)) {
                parts.push(`$(error) ${percent(failureRatePercent(op.count, op.failedCount))} failing`);
            }
            if (isSlow(op, thresholds)) {
                parts.push(`$(watch) p95 ${duration(op.p95Ms)}`);
            }
            if (!isFailing(op, thresholds) && !isSlow(op, thresholds)) {
                parts.push(`avg ${duration(op.avgMs)}`);
            }

            lenses.push(new vscode.CodeLens(range, {
                title: `$(pulse) ${parts.join(" • ")}`,
                command: "intellisight.showDashboard",
                tooltip: `${op.name}: ${op.count} requests, avg ${duration(op.avgMs)}, p95 ${duration(op.p95Ms)}`,
            }));
        }

        return lenses;
    }

    dispose(): void {
        this._onDidChange.dispose();
    }
}

function extractMethodName(raw: string): string | null {
    if (!raw) return null;
    let text = raw.trim();
    if (text.startsWith("at ")) text = text.substring(3).trim();
    const paren = text.indexOf("(");
    if (paren >= 0) text = text.substring(0, paren).trim();
    const dot = text.lastIndexOf(".");
    if (dot <= 0) return null;
    return text.substring(dot + 1);
}

function extractActionFromRoute(operationName: string): string | null {
    if (!operationName) return null;
    const space = operationName.indexOf(" ");
    const path = space > 0 ? operationName.substring(space + 1) : operationName;
    const segments = path.split("/").filter(Boolean);
    return segments.length >= 2 ? segments[segments.length - 1] : segments[0] || null;
}

function findMethodInDocument(text: string, methodName: string): number {
    const pattern = new RegExp(`\\b${escapeRegex(methodName)}\\s*[(<]`, "g");
    let match: RegExpExecArray | null;
    while ((match = pattern.exec(text)) !== null) {
        const before = text.substring(Math.max(0, match.index - 200), match.index);
        if (/\b(public|private|protected|internal|static|async|override|virtual|abstract)\s/.test(before)) {
            return match.index;
        }
    }
    return -1;
}

function escapeRegex(s: string): string {
    return s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}
