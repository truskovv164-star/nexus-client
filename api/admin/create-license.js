const crypto = require("node:crypto");
const { supabase, sendError } = require("../../lib/license-store");

module.exports = async function handler(req, res) {
  if (req.method !== "POST") return res.status(405).json({ error: "Method not allowed." });
  const expected = process.env.LICENSE_ADMIN_SECRET;
  const supplied = req.headers["x-admin-secret"];
  if (!expected || !supplied || supplied !== expected)
    return res.status(401).json({ error: "Unauthorized." });

  try {
    const durationDays = Number(req.body?.durationDays ?? 30);
    if (![30, 90].includes(durationDays))
      return res.status(400).json({ error: "durationDays must be 30 or 90." });

    const key = "NEXUS-" + crypto.randomBytes(4).toString("hex").toUpperCase() +
      "-" + crypto.randomBytes(4).toString("hex").toUpperCase();
    const pepper = process.env.LICENSE_HASH_PEPPER || "";
    const keyHash = crypto.createHash("sha256").update(key + pepper).digest("hex");
    const expiresAt = new Date(Date.now() + durationDays * 24 * 60 * 60 * 1000).toISOString();
    await supabase("nexus_licenses", "POST", {
      key_hash: keyHash,
      expires_at: expiresAt,
      status: "active"
    });
    return res.status(201).json({ key, expiresAt, durationDays });
  } catch (error) {
    return sendError(res, error);
  }
};