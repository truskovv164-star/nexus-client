const crypto = require("node:crypto");

function hashKey(key) {
  const pepper = process.env.LICENSE_HASH_PEPPER || "";
  return crypto.createHash("sha256").update(key.trim().toUpperCase() + pepper).digest("hex");
}

function hashDevice(deviceId) {
  return crypto.createHash("sha256").update(deviceId.trim()).digest("hex");
}

async function supabase(path, method = "GET", body) {
  const url = process.env.SUPABASE_URL;
  const serviceKey = process.env.SUPABASE_SERVICE_ROLE_KEY;
  if (!url || !serviceKey) {
    const error = new Error("License database is not configured. Set SUPABASE_URL and SUPABASE_SERVICE_ROLE_KEY.");
    error.statusCode = 503;
    throw error;
  }

  const response = await fetch(url.replace(/\/$/, "") + "/rest/v1/" + path, {
    method,
    headers: {
      apikey: serviceKey,
      Authorization: "Bearer " + serviceKey,
      "Content-Type": "application/json",
      Prefer: method === "GET" ? "return=minimal" : "return=representation"
    },
    body: body === undefined ? undefined : JSON.stringify(body)
  });

  const text = await response.text();
  let data = null;
  try { data = text ? JSON.parse(text) : null; } catch { data = text; }
  if (!response.ok) {
    const error = new Error(typeof data === "string" ? data : (data?.message || "License database request failed."));
    error.statusCode = response.status;
    throw error;
  }
  return data;
}

function sendError(res, error) {
  const status = Number(error.statusCode) || 500;
  res.status(status).json({ valid: false, error: status === 500 ? "Internal license service error." : error.message });
}

module.exports = { hashKey, hashDevice, supabase, sendError };