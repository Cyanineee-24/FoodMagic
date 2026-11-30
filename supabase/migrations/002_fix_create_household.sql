-- Food Magic: fix create_household. Run in the Supabase SQL editor after 001_init.sql.
--
-- On Supabase, pgcrypto lives in the "extensions" schema. create_household set its search_path
-- to "public" only, so gen_random_bytes() was not found and every new household failed with
-- "function gen_random_bytes(integer) does not exist". This version calls it by its full name.

create or replace function create_household(p_name text, p_user_name text) returns households
language plpgsql security definer set search_path = public as $$
declare h households; code text;
begin
  if auth.uid() is null then raise exception 'NOT_SIGNED_IN'; end if;
  loop
    code := 'FM-' || upper(substr(encode(extensions.gen_random_bytes(4), 'base64'), 1, 4));
    code := translate(code, '+/=0O1I', 'XYZ8Q7L');
    exit when not exists (select 1 from households where invite_code = code);
  end loop;
  insert into households(name, invite_code) values (p_name, code) returning * into h;
  insert into profiles(id, household_id, name) values (auth.uid(), h.id, p_user_name)
    on conflict (id) do update set household_id = h.id, name = excluded.name;
  return h;
end $$;

grant execute on function create_household(text, text) to authenticated;
