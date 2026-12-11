"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.duration = duration;
exports.percent = percent;
exports.ago = ago;
exports.truncate = truncate;
function duration(milliseconds) {
    if (isNaN(milliseconds) || milliseconds <= 0)
        return "0 ms";
    if (milliseconds < 1000)
        return Math.round(milliseconds) + " ms";
    if (milliseconds < 60000)
        return (milliseconds / 1000).toFixed(2) + " s";
    return (milliseconds / 60000).toFixed(1) + " min";
}
function percent(value) {
    const str = value >= 10 || value === 0 ? Math.round(value).toString() : value.toFixed(1);
    return str + "%";
}
function ago(when) {
    if (!when)
        return "";
    const diff = Date.now() - new Date(when).getTime();
    const minutes = diff / 60000;
    if (minutes < 1)
        return "just now";
    if (minutes < 60)
        return Math.floor(minutes) + " min ago";
    const hours = minutes / 60;
    if (hours < 24)
        return Math.floor(hours) + " h ago";
    return Math.floor(hours / 24) + " d ago";
}
function truncate(text, max) {
    if (!text)
        return "";
    text = text.replace(/\r/g, " ").replace(/\n/g, " ").trim();
    return text.length <= max ? text : text.substring(0, max - 1) + "…";
}
//# sourceMappingURL=format.js.map