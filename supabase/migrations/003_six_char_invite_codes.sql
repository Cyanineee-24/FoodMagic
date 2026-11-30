-- Food Magic: invite codes go from 4 to 6 characters (FM-7K2Q -> FM-7K2Q9P).
-- Run in the Supabase SQL editor after 002_fix_create_household.sql.
--
-- 4 characters allow about a million codes, few enough to guess. 6 characters allow about a billion.
-- Characters that are easy to confuse (0/O, 1/I) are never used.

create or replace function new_invite_code() returns text
language plpgsql volatile set search_path = public as $$
declare code text;
begin
  loop
    code := 'FM-' || translate(upper(substr(encode(extensions.gen_random_bytes(6), 'base64'), 1, 6)), '+/=0O1I', 'XYZ8Q7L');
    exit when not exists (select 1 from households where invite_code = code);
  end loop;
  return code;
end $$;

create or replace function create_household(p_name text, p_user_name text) returns households
language plpgsql security definer set search_path = public as $$
declare h households;
begin
  if auth.uid() is null then raise exception 'NOT_SIGNED_IN'; end if;
  insert into households(name, invite_code) values (p_name, new_invite_code()) returning * into h;
  insert into profiles(id, household_id, name) values (auth.uid(), h.id, p_user_name)
    on conflict (id) do update set household_id = h.id, name = excluded.name;
  return h;
end $$;

grant execute on function create_household(text, text) to authenticated;
-- Only create_household (which runs as the owner) needs it.
revoke execute on function new_invite_code() from public, anon, authenticated;

-- Give existing households a 6-character code. Share the new code from the Household page.
update households set invite_code = new_invite_code() where length(invite_code) <> 9;

alter table households drop constraint if exists invite_code_format;
alter table households add constraint invite_code_format check (invite_code ~ '^FM-[A-Z0-9]{6}$');
