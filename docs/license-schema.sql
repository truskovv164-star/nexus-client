create extension if not exists pgcrypto;

create table if not exists public.nexus_licenses (
  id uuid primary key default gen_random_uuid(),
  key_hash text not null unique,
  expires_at timestamptz not null,
  status text not null default 'active' check (status in ('active', 'revoked')),
  device_hash text,
  created_at timestamptz not null default now()
);

alter table public.nexus_licenses enable row level security;

-- Do not create public policies. The Vercel API uses the Supabase service-role
-- key on the server only; never put that key in the launcher or browser code.
