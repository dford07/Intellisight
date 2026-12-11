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
exports.listSubscriptions = listSubscriptions;
exports.listAppInsightsResources = listAppInsightsResources;
exports.getSnapshot = getSnapshot;
const https = __importStar(require("https"));
const azureAuth_1 = require("./azureAuth");
const queries = __importStar(require("./queries"));
const AI_SCOPE = "https://api.applicationinsights.io/.default";
const ARM_SCOPE = "https://management.azure.com/.default";
const AI_ENDPOINT = "https://api.applicationinsights.io/v1/apps/";
const ARM_ENDPOINT = "https://management.azure.com";
function httpJson(method, url, token, body) {
    return new Promise((resolve, reject) => {
        const parsed = new URL(url);
        const options = {
            hostname: parsed.hostname,
            path: parsed.pathname + parsed.search,
            method,
            headers: {
                Authorization: `Bearer ${token}`,
                Accept: "application/json",
                "User-Agent": "Intellisight/1.0",
            },
        };
        if (body) {
            options.headers["Content-Type"] = "application/json";
        }
        const req = https.request(options, (res) => {
            let data = "";
            res.on("data", (chunk) => (data += chunk));
            res.on("end", () => {
                if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
                    try {
                        resolve(data ? JSON.parse(data) : {});
                    }
                    catch {
                        resolve({});
                    }
                }
                else {
                    let detail = "";
                    try {
                        const err = JSON.parse(data);
                        detail = err?.error?.message || "";
                    }
                    catch { /* not JSON */ }
                    const code = res.statusCode || 0;
                    if (code === 401 || code === 403) {
                        reject(new Error(`Access denied (${code}). Your account needs at least the Reader role. ${detail}`));
                    }
                    else {
                        reject(new Error(`Azure returned HTTP ${code}${detail ? ": " + detail : "."}`));
                    }
                }
            });
        });
        req.on("error", reject);
        req.setTimeout(100000, () => { req.destroy(); reject(new Error("Request timed out.")); });
        if (body) {
            req.write(JSON.stringify(body));
        }
        req.end();
    });
}
function parseTable(response) {
    const tables = response?.tables;
    if (!Array.isArray(tables) || tables.length === 0)
        return null;
    const table = tables[0];
    const columns = new Map();
    (table.columns ?? []).forEach((col, i) => {
        if (col.name)
            columns.set(col.name.toLowerCase(), i);
    });
    return { columns, rows: table.rows ?? [] };
}
function cell(t, row, col) {
    const idx = t.columns.get(col.toLowerCase());
    if (idx === undefined)
        return null;
    const r = t.rows[row];
    if (!r || idx >= r.length)
        return null;
    return r[idx] ?? null;
}
function str(t, row, col) {
    const v = cell(t, row, col);
    return v == null ? "" : String(v);
}
function num(t, row, col) {
    const v = cell(t, row, col);
    if (v == null)
        return 0;
    const n = Number(v);
    return isNaN(n) || !isFinite(n) ? 0 : n;
}
function int(t, row, col) {
    return Math.round(num(t, row, col));
}
async function runQuery(appId, kql, timeRangeHours, tenantId) {
    const token = await (0, azureAuth_1.getAccessToken)(AI_SCOPE, tenantId);
    const url = AI_ENDPOINT + encodeURIComponent(appId) + "/query";
    const hours = Math.floor(timeRangeHours);
    const body = { query: kql, timespan: `PT${hours}H` };
    const response = await httpJson("POST", url, token, body);
    return parseTable(response);
}
async function listSubscriptions(tenantId) {
    const token = await (0, azureAuth_1.getAccessToken)(ARM_SCOPE, tenantId);
    const result = [];
    let url = ARM_ENDPOINT + "/subscriptions?api-version=2022-12-01";
    while (url) {
        const page = await httpJson("GET", url, token);
        for (const item of page.value ?? []) {
            result.push({
                id: item.subscriptionId,
                name: item.displayName,
                tenantId: item.tenantId,
            });
        }
        url = page.nextLink || null;
    }
    return result.sort((a, b) => a.name.localeCompare(b.name));
}
async function listAppInsightsResources(tenantId) {
    const token = await (0, azureAuth_1.getAccessToken)(ARM_SCOPE, tenantId);
    const subs = await listSubscriptions(tenantId);
    const subNames = new Map(subs.map((s) => [s.id, s.name]));
    const graphUrl = ARM_ENDPOINT + "/providers/Microsoft.ResourceGraph/resources?api-version=2022-10-01";
    const graphQuery = "resources | where type =~ 'microsoft.insights/components' " +
        "| project id, name, resourceGroup, subscriptionId, location, appId = tostring(properties.AppId) " +
        "| order by name asc";
    let resources;
    try {
        const page = await httpJson("POST", graphUrl, token, {
            query: graphQuery,
            options: { resultFormat: "objectArray", "$top": 1000 },
        });
        resources = (page.data ?? []).map((item) => ({
            resourceId: item.id,
            name: item.name,
            resourceGroup: item.resourceGroup,
            subscriptionId: item.subscriptionId,
            subscriptionName: subNames.get(item.subscriptionId) ?? item.subscriptionId,
            location: item.location,
            appId: item.appId,
        }));
    }
    catch {
        resources = [];
        for (const sub of subs) {
            try {
                let url = ARM_ENDPOINT + `/subscriptions/${sub.id}/providers/Microsoft.Insights/components?api-version=2020-02-02`;
                while (url) {
                    const page = await httpJson("GET", url, token);
                    for (const item of page.value ?? []) {
                        resources.push({
                            resourceId: item.id,
                            name: item.name,
                            resourceGroup: resourceGroupFromId(item.id),
                            subscriptionId: sub.id,
                            subscriptionName: sub.name,
                            location: item.location,
                            appId: item.properties?.AppId ?? "",
                        });
                    }
                    url = page.nextLink || null;
                }
            }
            catch { /* skip inaccessible subscription */ }
        }
    }
    return resources.filter((r) => r.appId).sort((a, b) => a.name.localeCompare(b.name));
}
function resourceGroupFromId(id) {
    const parts = id.split("/").filter(Boolean);
    for (let i = 0; i < parts.length - 1; i++) {
        if (parts[i].toLowerCase() === "resourcegroups")
            return parts[i + 1];
    }
    return "";
}
function parseFrames(json) {
    if (!json)
        return [];
    try {
        const arr = JSON.parse(json);
        if (!Array.isArray(arr))
            return [];
        return arr
            .map((item) => ({
            level: Number(item.level) || 0,
            method: item.method ?? "",
            assembly: item.assembly ?? "",
            fileName: item.fileName ?? "",
            line: Number(item.line) || 0,
        }))
            .sort((a, b) => a.level - b.level);
    }
    catch {
        return [];
    }
}
async function getSnapshot(resource, timeRangeHours, tenantId) {
    const warnings = [];
    async function run(name, kql) {
        try {
            return await runQuery(resource.appId, kql, timeRangeHours, tenantId);
        }
        catch (e) {
            warnings.push(`${name}: ${e.message}`);
            return null;
        }
    }
    const [tOverview, tExceptions, tRequests, tDeps, tAvail, tMetrics] = await Promise.all([
        run("Overview", queries.overview),
        run("Exceptions", queries.exceptions),
        run("Requests", queries.requests),
        run("Dependencies", queries.dependencies),
        run("Availability", queries.availability),
        run("Metrics", queries.metrics),
    ]);
    if ([tOverview, tExceptions, tRequests, tDeps, tAvail, tMetrics].every((t) => t === null) && warnings.length > 0) {
        throw new Error(warnings[0]);
    }
    const overview = tOverview && tOverview.rows.length > 0
        ? {
            requests: int(tOverview, 0, "Requests"),
            failedRequests: int(tOverview, 0, "FailedRequests"),
            avgRequestMs: num(tOverview, 0, "AvgRequestMs"),
            p95RequestMs: num(tOverview, 0, "P95RequestMs"),
            exceptions: int(tOverview, 0, "Exceptions"),
            dependencies: int(tOverview, 0, "Dependencies"),
            failedDependencies: int(tOverview, 0, "FailedDependencies"),
        }
        : { requests: 0, failedRequests: 0, avgRequestMs: 0, p95RequestMs: 0, exceptions: 0, dependencies: 0, failedDependencies: 0 };
    const exceptionsList = [];
    if (tExceptions) {
        for (let i = 0; i < tExceptions.rows.length; i++) {
            const msg = str(tExceptions, i, "Message") || str(tExceptions, i, "InnerMessage");
            exceptionsList.push({
                problemId: str(tExceptions, i, "problemId"),
                type: str(tExceptions, i, "type"),
                message: msg,
                method: str(tExceptions, i, "method"),
                assembly: str(tExceptions, i, "assembly"),
                operationName: str(tExceptions, i, "Operation"),
                count: int(tExceptions, i, "Count"),
                affectedUsers: int(tExceptions, i, "Users"),
                lastSeen: str(tExceptions, i, "LastSeen") || null,
                frames: parseFrames(str(tExceptions, i, "Frames")),
                primaryMethodKey: null,
                primaryFileName: null,
                primaryLine: 0,
            });
        }
    }
    const operationsList = [];
    if (tRequests) {
        for (let i = 0; i < tRequests.rows.length; i++) {
            operationsList.push({
                name: str(tRequests, i, "name"),
                count: int(tRequests, i, "Count"),
                failedCount: int(tRequests, i, "Failed"),
                avgMs: num(tRequests, i, "AvgMs"),
                p50Ms: num(tRequests, i, "P50Ms"),
                p95Ms: num(tRequests, i, "P95Ms"),
                p99Ms: num(tRequests, i, "P99Ms"),
            });
        }
    }
    const depsList = [];
    if (tDeps) {
        for (let i = 0; i < tDeps.rows.length; i++) {
            depsList.push({
                type: str(tDeps, i, "type"),
                target: str(tDeps, i, "target"),
                name: str(tDeps, i, "name"),
                count: int(tDeps, i, "Count"),
                failedCount: int(tDeps, i, "Failed"),
                avgMs: num(tDeps, i, "AvgMs"),
                p95Ms: num(tDeps, i, "P95Ms"),
            });
        }
    }
    const availList = [];
    if (tAvail) {
        for (let i = 0; i < tAvail.rows.length; i++) {
            availList.push({
                testName: str(tAvail, i, "name"),
                location: str(tAvail, i, "location"),
                total: int(tAvail, i, "Total"),
                failed: int(tAvail, i, "Failed"),
                avgMs: num(tAvail, i, "AvgMs"),
                lastFailure: str(tAvail, i, "LastFailure") || null,
            });
        }
    }
    const metricsList = [];
    if (tMetrics) {
        for (let i = 0; i < tMetrics.rows.length; i++) {
            metricsList.push({
                source: str(tMetrics, i, "Source"),
                name: str(tMetrics, i, "Name"),
                avg: num(tMetrics, i, "Avg"),
                min: num(tMetrics, i, "Min"),
                max: num(tMetrics, i, "Max"),
                samples: int(tMetrics, i, "Samples"),
            });
        }
    }
    return {
        resource,
        retrievedAt: new Date().toISOString(),
        timeRangeHours,
        overview,
        exceptions: exceptionsList,
        operations: operationsList,
        dependencies: depsList,
        availability: availList,
        metrics: metricsList,
        warnings,
    };
}
//# sourceMappingURL=appInsightsClient.js.map