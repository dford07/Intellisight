"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.getAccessToken = getAccessToken;
const child_process_1 = require("child_process");
const os_1 = require("os");
const cache = new Map();
const EXPIRY_MARGIN_MS = 5 * 60 * 1000;
async function getAccessToken(scope, tenantId) {
    const key = scope + "|" + (tenantId ?? "");
    const cached = cache.get(key);
    if (cached && cached.expiresOn - EXPIRY_MARGIN_MS > Date.now()) {
        return cached.token;
    }
    const token = await getTokenFromCli(scope, tenantId);
    cache.set(key, token);
    return token.token;
}
function getTokenFromCli(scope, tenantId) {
    return new Promise((resolve, reject) => {
        const args = ["account", "get-access-token", "--scope", scope, "--output", "json"];
        if (tenantId) {
            args.push("--tenant", tenantId);
        }
        const isWindows = (0, os_1.platform)() === "win32";
        const cmd = isWindows ? "cmd.exe" : "az";
        const cmdArgs = isWindows ? ["/c", "az", ...args] : args;
        (0, child_process_1.execFile)(cmd, cmdArgs, { timeout: 60000 }, (error, stdout, stderr) => {
            if (error) {
                const msg = stderr?.trim() || error.message;
                reject(new Error(`Azure CLI sign-in failed. Run 'az login' and try again. ${msg}`));
                return;
            }
            try {
                const obj = JSON.parse(stdout);
                const token = obj.accessToken;
                if (!token) {
                    reject(new Error("The Azure CLI did not return an access token."));
                    return;
                }
                let expiresOn;
                if (obj.expires_on) {
                    expiresOn = Number(obj.expires_on) * 1000;
                }
                else if (obj.expiresOn) {
                    expiresOn = new Date(obj.expiresOn).getTime();
                }
                else {
                    expiresOn = Date.now() + 30 * 60 * 1000;
                }
                resolve({ token, expiresOn });
            }
            catch {
                reject(new Error("Failed to parse Azure CLI response."));
            }
        });
    });
}
//# sourceMappingURL=azureAuth.js.map