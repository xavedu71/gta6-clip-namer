-- Banque d'assets partagée de Leonida Studio (à coller dans Supabase → SQL Editor, une seule fois).
-- Lecture publique (clé anon) ; écriture réservée au relais Cloudflare (clé service, jamais dans l'appli).

create table if not exists public.bank_assets (
  id bigint generated always as identity primary key,
  category text not null check (category in ('vehicules','personnages','armes','items','interface_hud','effets_badges')),
  name text not null,
  path text not null,
  width int,
  height int,
  source_url text,
  updated_at timestamptz not null default now(),
  unique (category, name)
);

alter table public.bank_assets enable row level security;
drop policy if exists "lecture publique" on public.bank_assets;
create policy "lecture publique" on public.bank_assets for select to anon, authenticated using (true);
-- aucune policy insert/update/delete : seule la clé service (relais) peut écrire

create or replace function public.bank_touch() returns trigger language plpgsql as $$
begin new.updated_at = now(); return new; end $$;
drop trigger if exists bank_touch on public.bank_assets;
create trigger bank_touch before update on public.bank_assets for each row execute function public.bank_touch();

-- bucket public en lecture seule
insert into storage.buckets (id, name, public) values ('assets-bank', 'assets-bank', true)
on conflict (id) do update set public = true;
