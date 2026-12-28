# NEXUS subscription licenses (30 / 90 days)

The launcher does not trust the PC clock. It validates every launch against the NEXUS API, and a license is bound to the first PC that activates it.

## 1. Create the Supabase table

Open the Supabase SQL Editor for your project and run the contents of [license-schema.sql](license-schema.sql).

## 2. Add Vercel environment variables

In Vercel → Project → Settings → Environment Variables, add these values for Production (and Preview if you test there):

- `SUPABASE_URL`: the Supabase project URL.
- `SUPABASE_SERVICE_ROLE_KEY`: the Supabase service-role key. Keep it server-side; never put it in the launcher or browser code.
- `LICENSE_ADMIN_SECRET`: a long random admin secret used to issue license keys.
- `LICENSE_HASH_PEPPER`: another long random secret used when hashing license keys.

Redeploy the Vercel project after saving the variables.

## 3. Issue a license after payment

Send a POST request to:

`https://nexus-client1.vercel.app/api/admin/create-license`

Include the header `x-admin-secret: YOUR_LICENSE_ADMIN_SECRET` and a JSON body `{"durationDays":30}` or `{"durationDays":90}`.

The API returns a one-time key and an expiry timestamp exactly 30 or 90 days after issuance, based on `durationDays` (`30` or `90`). Send that key to the customer after confirming payment. Do not share the admin secret.

Example PowerShell:

```powershell
$headers = @{ "x-admin-secret" = "YOUR_LICENSE_ADMIN_SECRET" }
Invoke-RestMethod -Method Post -Uri "https://nexus-client1.vercel.app/api/admin/create-license" -Headers $headers -ContentType "application/json" -Body "{}"
```

## 4. Customer activation

The customer pastes the key into NEXUS Launcher → Settings → Monthly Access. The owner can create 30- or 90-day keys from Settings → Administration by entering the Vercel `LICENSE_ADMIN_SECRET`; the secret is not saved by the launcher. The API binds it to that PC. Every time the player presses Play, the launcher checks the license against server time. Expired, revoked, offline, or different-device licenses are rejected.

## Important operating notes

- The validity period is 30 × 24 or 90 × 24 hours from key creation, not a calendar month.
- One key is intended for one PC.
- This is an online check: the launcher needs internet access to start the game.
- To revoke a key, change its `status` to `revoked` in the Supabase table.
- Never expose the Supabase service-role key or the admin secret in client-side code.
