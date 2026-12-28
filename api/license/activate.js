const { hashKey, hashDevice, supabase, sendError } = require("../../lib/license-store");

module.exports = async function handler(req, res) {
  if (req.method !== "POST") return res.status(405).json({ valid: false, error: "Method not allowed." });
  try {
    const { key, deviceId } = req.body || {};
    if (typeof key !== "string" || key.trim().length < 8 ||
        typeof deviceId !== "string" || deviceId.trim().length < 8) {
      return res.status(400).json({ valid: false, error: "A valid license key and device ID are required." });
    }

    const keyHash = hashKey(key);
    const rows = await supabase(
      "nexus_licenses?key_hash=eq." + encodeURIComponent(keyHash) +
      "&select=id,expires_at,status,device_hash&limit=1"
    );
    const license = Array.isArray(rows) ? rows[0] : null;
    if (!license || license.status !== "active")
      return res.status(403).json({ valid: false, error: "License key is invalid or inactive." });

    const now = Date.now();
    const expiresAt = Date.parse(license.expires_at);
    if (!Number.isFinite(expiresAt) || expiresAt <= now)
      return res.status(403).json({ valid: false, error: "License expired. Access is limited to 30 days from issue." });

    const deviceHash = hashDevice(deviceId);
    if (license.device_hash && license.device_hash !== deviceHash)
      return res.status(409).json({ valid: false, error: "This license is already activated on another PC." });

    if (!license.device_hash) {
      const updated = await supabase(
        "nexus_licenses?id=eq." + encodeURIComponent(license.id) + "&device_hash=is.null",
        "PATCH",
        { device_hash: deviceHash }
      );
      if (!Array.isArray(updated) || updated.length === 0)
        return res.status(409).json({ valid: false, error: "License activation changed concurrently. Try again." });
    }

    return res.status(200).json({ valid: true, expiresAt: license.expires_at, serverTime: new Date().toISOString() });
  } catch (error) {
    return sendError(res, error);
  }
};