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
exports.IntellisightCodeLensProvider = void 0;
const vscode = __importStar(require("vscode"));
const models_1 = require("./models");
const format_1 = require("./format");
class IntellisightCodeLensProvider {
    store;
    _onDidChange = new vscode.EventEmitter();
    onDidChangeCodeLenses = this._onDidChange.event;
    constructor(store) {
        this.store = store;
        store.onDidChange(() => this._onDidChange.fire());
    }
    provideCodeLenses(document) {
        const cfg = vscode.workspace.getConfiguration("intellisight");
        if (!cfg.get("showCodeLens", true))
            return [];
        const snapshot = this.store.snapshot;
        if (!snapshot)
            return [];
        const lenses = [];
        const text = document.getText();
        const thresholds = this.store.getThresholds();
        for (const exception of snapshot.exceptions) {
            if (!exception.method)
                continue;
            const methodName = extractMethodName(exception.method);
            if (!methodName)
                continue;
            const pos = findMethodInDocument(text, methodName);
            if (pos < 0)
                continue;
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
            if (!op.name)
                continue;
            const actionName = extractActionFromRoute(op.name);
            if (!actionName)
                continue;
            const pos = findMethodInDocument(text, actionName);
            if (pos < 0)
                continue;
            const line = document.positionAt(pos).line;
            const range = new vscode.Range(line, 0, line, 0);
            const parts = [];
            parts.push(`${op.count.toLocaleString()} reqs`);
            if ((0, models_1.isFailing)(op, thresholds)) {
                parts.push(`$(error) ${(0, format_1.percent)((0, models_1.failureRatePercent)(op.count, op.failedCount))} failing`);
            }
            if ((0, models_1.isSlow)(op, thresholds)) {
                parts.push(`$(watch) p95 ${(0, format_1.duration)(op.p95Ms)}`);
            }
            if (!(0, models_1.isFailing)(op, thresholds) && !(0, models_1.isSlow)(op, thresholds)) {
                parts.push(`avg ${(0, format_1.duration)(op.avgMs)}`);
            }
            lenses.push(new vscode.CodeLens(range, {
                title: `$(pulse) ${parts.join(" • ")}`,
                command: "intellisight.showDashboard",
                tooltip: `${op.name}: ${op.count} requests, avg ${(0, format_1.duration)(op.avgMs)}, p95 ${(0, format_1.duration)(op.p95Ms)}`,
            }));
        }
        return lenses;
    }
    dispose() {
        this._onDidChange.dispose();
    }
}
exports.IntellisightCodeLensProvider = IntellisightCodeLensProvider;
function extractMethodName(raw) {
    if (!raw)
        return null;
    let text = raw.trim();
    if (text.startsWith("at "))
        text = text.substring(3).trim();
    const paren = text.indexOf("(");
    if (paren >= 0)
        text = text.substring(0, paren).trim();
    const dot = text.lastIndexOf(".");
    if (dot <= 0)
        return null;
    return text.substring(dot + 1);
}
function extractActionFromRoute(operationName) {
    if (!operationName)
        return null;
    const space = operationName.indexOf(" ");
    const path = space > 0 ? operationName.substring(space + 1) : operationName;
    const segments = path.split("/").filter(Boolean);
    return segments.length >= 2 ? segments[segments.length - 1] : segments[0] || null;
}
function findMethodInDocument(text, methodName) {
    const pattern = new RegExp(`\\b${escapeRegex(methodName)}\\s*[(<]`, "g");
    let match;
    while ((match = pattern.exec(text)) !== null) {
        const before = text.substring(Math.max(0, match.index - 200), match.index);
        if (/\b(public|private|protected|internal|static|async|override|virtual|abstract)\s/.test(before)) {
            return match.index;
        }
    }
    return -1;
}
function escapeRegex(s) {
    return s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}
//# sourceMappingURL=codeLens.js.map