"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.defaultThresholds = defaultThresholds;
exports.failureRatePercent = failureRatePercent;
exports.availabilityPercent = availabilityPercent;
exports.isSlow = isSlow;
exports.isFailing = isFailing;
exports.isSlowDep = isSlowDep;
exports.isFailingDep = isFailingDep;
exports.isUnavailable = isUnavailable;
exports.shortType = shortType;
function defaultThresholds() {
    return {
        slowRequestP95Ms: 1000,
        slowDependencyP95Ms: 1000,
        failureRatePercent: 5,
        availabilityPercent: 99,
        minimumSamples: 5,
    };
}
function failureRatePercent(count, failed) {
    return count > 0 ? (100.0 * failed) / count : 0;
}
function availabilityPercent(total, failed) {
    return total > 0 ? (100.0 * (total - failed)) / total : 100;
}
function isSlow(op, t) {
    return op.count >= t.minimumSamples && op.p95Ms >= t.slowRequestP95Ms;
}
function isFailing(op, t) {
    return op.count >= t.minimumSamples && op.failedCount > 0 && failureRatePercent(op.count, op.failedCount) >= t.failureRatePercent;
}
function isSlowDep(d, t) {
    return d.count >= t.minimumSamples && d.p95Ms >= t.slowDependencyP95Ms;
}
function isFailingDep(d, t) {
    return d.count >= t.minimumSamples && d.failedCount > 0 && failureRatePercent(d.count, d.failedCount) >= t.failureRatePercent;
}
function isUnavailable(a, t) {
    return a.total > 0 && a.failed > 0 && availabilityPercent(a.total, a.failed) < t.availabilityPercent;
}
function shortType(type) {
    if (!type)
        return "Exception";
    const dot = type.lastIndexOf(".");
    return dot >= 0 && dot < type.length - 1 ? type.substring(dot + 1) : type;
}
//# sourceMappingURL=models.js.map