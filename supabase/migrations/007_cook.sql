-- Food Magic: cooking, household recipes and recipe photos. Run in the Supabase SQL editor after 006.
-- Safe to run more than once.

-- Cook a recipe: take the used amounts out of the fridge and write cook_log, all in one transaction.
-- p_deductions is a JSON array of {"ingredient_id": 12, "amount": 250} in each ingredient's base unit.
-- The app works the amounts out (scaled to the number of people, staples left out). Amounts never go
-- below 0. Runs as the caller, so Row Level Security keeps it to their household.
create or replace function cook_recipe(
  p_source recipe_source, p_recipe_id bigint, p_spoonacular_id int, p_people int, p_deductions jsonb
) returns bigint
language plpgsql security invoker set search_path = public as $$
declare h uuid := my_household(); log_id bigint; d jsonb;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if p_people is null or p_people < 1 then raise exception 'PEOPLE_MUST_BE_POSITIVE'; end if;

  for d in select * from jsonb_array_elements(coalesce(p_deductions, '[]'::jsonb)) loop
    if (d->>'amount')::numeric > 0 then
      update fridge_items
         set quantity = greatest(0, quantity - (d->>'amount')::numeric), updated_by = auth.uid(), updated_at = now()
       where household_id = h and ingredient_id = (d->>'ingredient_id')::bigint;
    end if;
  end loop;

  insert into cook_log (household_id, source, recipe_id, spoonacular_id, people, cooked_by)
  values (h, p_source, p_recipe_id, p_spoonacular_id, p_people, auth.uid())
  returning id into log_id;
  return log_id;
end $$;

-- Save a household recipe and its ingredients together (both or neither).
-- p_recipe: {"name", "tagline", "meal_types": ["lunch"], "servings", "prep_minutes", "cook_minutes",
--            "difficulty", "method": ["step 1", ...], "photo_path"}
-- p_ingredients: [{"ingredient_id": 12, "quantity": 300}, ...] in base units for the stated servings.
create or replace function create_household_recipe(p_recipe jsonb, p_ingredients jsonb) returns bigint
language plpgsql security invoker set search_path = public as $$
declare h uuid := my_household(); rid bigint;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if coalesce(trim(p_recipe->>'name'), '') = '' then raise exception 'NAME_REQUIRED'; end if;
  if jsonb_array_length(coalesce(p_ingredients, '[]'::jsonb)) = 0 then raise exception 'INGREDIENTS_REQUIRED'; end if;

  insert into recipes (household_id, name, tagline, meal_types, servings, prep_minutes, cook_minutes,
                       difficulty, method, photo_path, created_by)
  values (
    h,
    trim(p_recipe->>'name'),
    nullif(trim(p_recipe->>'tagline'), ''),
    array(select jsonb_array_elements_text(p_recipe->'meal_types'))::meal_type[],
    (p_recipe->>'servings')::int,
    nullif(p_recipe->>'prep_minutes', '')::int,
    nullif(p_recipe->>'cook_minutes', '')::int,
    nullif(p_recipe->>'difficulty', ''),
    array(select jsonb_array_elements_text(p_recipe->'method')),
    nullif(p_recipe->>'photo_path', ''),
    auth.uid())
  returning id into rid;

  insert into recipe_ingredients (recipe_id, ingredient_id, quantity)
  select rid, (x->>'ingredient_id')::bigint, (x->>'quantity')::numeric
  from jsonb_array_elements(p_ingredients) x;

  return rid;
end $$;

revoke execute on function cook_recipe(recipe_source, bigint, int, int, jsonb) from public, anon;
revoke execute on function create_household_recipe(jsonb, jsonb) from public, anon;
grant execute on function cook_recipe(recipe_source, bigint, int, int, jsonb) to authenticated;
grant execute on function create_household_recipe(jsonb, jsonb) to authenticated;

-- Recipe photos ------------------------------------------------------------------------------------------
-- Public bucket: photos are shown with a plain URL. Files go in a folder named after the household id,
-- and people can only upload to (or delete from) their own household's folder. Max 5 MB, images only.
insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('recipe-photos', 'recipe-photos', true, 5242880, array['image/jpeg', 'image/png', 'image/webp'])
on conflict (id) do update set
  public = excluded.public, file_size_limit = excluded.file_size_limit, allowed_mime_types = excluded.allowed_mime_types;

drop policy if exists "household uploads recipe photos" on storage.objects;
create policy "household uploads recipe photos" on storage.objects for insert to authenticated
  with check (bucket_id = 'recipe-photos' and (storage.foldername(name))[1] = public.my_household()::text);

drop policy if exists "household deletes recipe photos" on storage.objects;
create policy "household deletes recipe photos" on storage.objects for delete to authenticated
  using (bucket_id = 'recipe-photos' and (storage.foldername(name))[1] = public.my_household()::text);
