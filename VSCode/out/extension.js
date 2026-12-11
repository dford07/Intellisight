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
exports.activate = activate;
exports.deactivate = deactivate;
const vscode = __importStar(require("vscode"));
const store_1 = require("./store");
const codeLens_1 = require("./codeLens");
const diagnostics_1 = require("./diagnostics");
const dashboard_1 = require("./dashboard");
let store;
function activate(context) {
    store = new store_1.TelemetryStore();
    const codeLens = new codeLens_1.IntellisightCodeLensProvider(store);
    const diagnostics = new diagnostics_1.IntellisightDiagnostics(store);
    context.subscriptions.push(store, codeLens, diagnostics, vscode.languages.registerCodeLensProvider({ language: "csharp" }, codeLens), vscode.commands.registerCommand("intellisight.selectResource", () => store.selectResource()), vscode.commands.registerCommand("intellisight.refresh", () => store.refresh()), vscode.commands.registerCommand("intellisight.showDashboard", () => dashboard_1.DashboardPanel.show(store, context.extensionUri)));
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
function deactivate() {
    store?.dispose();
}
//# sourceMappingURL=extension.js.map