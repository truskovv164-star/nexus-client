const { hashKey, hashDevice, supabase, sendError } = require("../../lib/license-store");

module.exports = async function handler(req, res) {
  if (req.method !== "POST") return res.status(405).json({ valid: false, error: "Method not allowed." });
  try {
    const { key, deviceId } = req.body || {};
    if (typeof key !== "string" || typeof deviceId !== "string")
      return res.status(400).json({ valid: false, error: "License key and device ID are required." });

    const rows = await supabase(
      "nexus_licenses?key_hash=eq." + encodeURIComponent(hashKey(key)) +
      "&select=id,expires_at,status,device_hash&limit=1"
    );
    const license = Array.isArray(rows) ? rows[0] : null;
    if (!license || license.status !== "active")
      return res.status(403).json({ valid: false, error: "License is invalid or revoked." });
    if (Date.parse(license.expires_at) <= Date.now())
      return res.status(403).json({ valid: false, error: "License expired. Renew access to continue playing." });
    if (!license.device_hash || license.device_hash !== hashDevice(deviceId))
      return res.status(403).json({ valid: false, error: "License is not activated on this PC." });

    return res.status(200).json({ valid: true, expiresAt: license.expires_at, serverTime: new Date().toISOString() });
  } catch (error) {
    return sendError(res, error);
  }
};