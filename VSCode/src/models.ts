export interface AppInsightsResource {
    resourceId: string;
    name: string;
    resourceGroup: string;
    subscriptionId: string;
    subscriptionName: string;
    location: string;
    appId: string;
}

export interface AzureSubscription {
    id: string;
    name: string;
    tenantId: string;
}

export interface StackFrameInfo {
    level: number;
    method: string;
    assembly: string;
    fileName: string;
    line: number;
}

export interface ExceptionIssue {
    problemId: string;
    type: string;
    message: string;
    method: string;
    assembly: string;
    operationName: string;
    count: number;
    affectedUsers: number;
    lastSeen: string | null;
    frames: StackFrameInfo[];
    primaryMethodKey: string | null;
    primaryFileName: string | null;
    primaryLine: number;
}

export interface OperationStats {
    name: string;
    count: number;
    failedCount: number;
    avgMs: number;
    p50Ms: number;
    p95Ms: number;
    p99Ms: number;
}

export interface DependencyStats {
    type: string;
    target: string;
    name: string;
    count: number;
    failedCount: number;
    avgMs: number;
    p95Ms: number;
}

export interface AvailabilityStats {
    testName: string;
    location: string;
    total: number;
    failed: number;
    avgMs: number;
    lastFailure: string | null;
}

export interface MetricStats {
    source: string;
    name: string;
    avg: number;
    min: number;
    max: number;
    samples: number;
}

export interface OverviewStats {
    requests: number;
    failedRequests: number;
    avgRequestMs: number;
    p95RequestMs: number;
    exceptions: number;
    dependencies: number;
    failedDependencies: number;
}

export interface TelemetrySnapshot {
    resource: AppInsightsResource;
    retrievedAt: string;
    timeRangeHours: number;
    overview: OverviewStats;
    exceptions: ExceptionIssue[];
    operations: OperationStats[];
    dependencies: DependencyStats[];
    availability: AvailabilityStats[];
    metrics: MetricStats[];
    warnings: string[];
}

export interface TracerThresholds {
    slowRequestP95Ms: number;
    slowDependencyP95Ms: number;
    failureRatePercent: number;
    availabilityPercent: number;
    minimumSamples: number;
}

export function defaultThresholds(): TracerThresholds {
    return {
        slowRequestP95Ms: 1000,
        slowDependencyP95Ms: 1000,
        failureRatePercent: 5,
        availabilityPercent: 99,
        minimumSamples: 5,
    };
}

export function failureRatePercent(count: number, failed: number): number {
    return count > 0 ? (100.0 * failed) / count : 0;
}

export function availabilityPercent(total: number, failed: number): number {
    return total > 0 ? (100.0 * (total - failed)) / total : 100;
}

export function isSlow(op: OperationStats, t: TracerThresholds): boolean {
    return op.count >= t.minimumSamples && op.p95Ms >= t.slowRequestP95Ms;
}

export function isFailing(op: OperationStats, t: TracerThresholds): boolean {
    return op.count >= t.minimumSamples && op.failedCount > 0 && failureRatePercent(op.count, op.failedCount) >= t.failureRatePercent;
}

export function isSlowDep(d: DependencyStats, t: TracerThresholds): boolean {
    return d.count >= t.minimumSamples && d.p95Ms >= t.slowDependencyP95Ms;
}

export function isFailingDep(d: DependencyStats, t: TracerThresholds): boolean {
    return d.count >= t.minimumSamples && d.failedCount > 0 && failureRatePercent(d.count, d.failedCount) >= t.failureRatePercent;
}

export function isUnavailable(a: AvailabilityStats, t: TracerThresholds): boolean {
    return a.total > 0 && a.failed > 0 && availabilityPercent(a.total, a.failed) < t.availabilityPercent;
}

export function shortType(type: string | null | undefined): string {
    if (!type) return "Exception";
    const dot = type.lastIndexOf(".");
    return dot >= 0 && dot < type.length - 1 ? type.substring(dot + 1) : type;
}
