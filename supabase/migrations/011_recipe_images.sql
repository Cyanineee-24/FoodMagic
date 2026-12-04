-- 011_recipe_images.sql
-- Recipe photos as a plain URL on the recipe.
--   * Built-in recipes point at a file shipped with the app: /images/recipes/{slug}.jpg
--   * Household recipes point at the public URL of their upload in the "recipe-images" bucket.
-- If a file is missing the app shows the coloured block instead, so this can run before the photos exist.
-- Older uploads keep working through photo_path (recipe-photos bucket, 007_cook.sql).
--
-- Run after 010. Safe to run more than once.

alter table recipes add column if not exists image_url text;

-- Only our own image folder or an https address (the Storage public URL). Stops odd values like javascript: or http:.
alter table recipes drop constraint if exists recipes_image_url_check;
alter table recipes add constraint recipes_image_url_check
  check (image_url is null or image_url like '/images/recipes/%' or image_url like 'https://%');

-- 1) Built-in recipes (household_id is null). Slugs are listed out so the file names are exact.
update recipes r
set image_url = '/images/recipes/' || v.slug || '.jpg'
from (values
  ('Chicken adobo',               'chicken-adobo'),
  ('Sinigang na baboy',           'sinigang-na-baboy'),
  ('Chicken tinola',              'chicken-tinola'),
  ('Nilagang baka',               'nilagang-baka'),
  ('Pancit canton',               'pancit-canton'),
  ('Pork sisig',                  'pork-sisig'),
  ('Champorado',                  'champorado'),
  ('Turon',                       'turon'),
  ('Kare-kare',                   'kare-kare'),
  ('Arroz caldo',                 'arroz-caldo'),
  ('Tortang talong',              'tortang-talong'),
  ('Ginisang monggo',             'ginisang-monggo'),
  ('Adobong sitaw',               'adobong-sitaw'),
  ('Lumpiang shanghai',           'lumpiang-shanghai'),
  ('Pork menudo',                 'pork-menudo'),
  ('Beef caldereta',              'beef-caldereta'),
  ('Bulalo',                      'bulalo'),
  ('Laing',                       'laing'),
  ('Ginataang kalabasa at sitaw', 'ginataang-kalabasa-at-sitaw'),
  ('Bistek tagalog',              'bistek-tagalog'),
  ('Lugaw',                       'lugaw'),
  ('Halo-halo',                   'halo-halo'),
  ('Buko juice',                  'buko-juice'),
  ('Sago''t gulaman',             'sagot-gulaman'),
  ('Puto',                        'puto'),
  ('Pinakbet',                    'pinakbet'),
  ('Chicken afritada',            'chicken-afritada'),
  ('Paksiw na bangus',            'paksiw-na-bangus')
) as v(name, slug)
where r.household_id is null and r.name = v.name;

-- 2) Saving a household recipe also saves its image_url (the upload's public URL).
create or replace function create_household_recipe(p_recipe jsonb, p_ingredients jsonb) returns bigint
language plpgsql security invoker set search_path = public as $$
declare h uuid := my_household(); rid bigint;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if coalesce(trim(p_recipe->>'name'), '') = '' then raise exception 'NAME_REQUIRED'; end if;
  if jsonb_array_length(coalesce(p_ingredients, '[]'::jsonb)) = 0 then raise exception 'INGREDIENTS_REQUIRED'; end if;

  insert into recipes (household_id, name, tagline, meal_types, servings, prep_minutes, cook_minutes,
                       difficulty, method, photo_path, image_url, created_by)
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
    nullif(p_recipe->>'image_url', ''),
    auth.uid())
  returning id into rid;

  insert into recipe_ingredients (recipe_id, ingredient_id, quantity)
  select rid, (x->>'ingredient_id')::bigint, (x->>'quantity')::numeric
  from jsonb_array_elements(p_ingredients) x;

  return rid;
end $$;

revoke execute on function create_household_recipe(jsonb, jsonb) from public, anon;
grant execute on function create_household_recipe(jsonb, jsonb) to authenticated;

-- 3) Public bucket for photos added with the Add recipe form: JPG or PNG, at most 2 MB.
--    Files go in a folder named after the household id; people can only upload to (or delete from)
--    their own household's folder. Anyone with the link can view, which is what a public URL needs.
insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('recipe-images', 'recipe-images', true, 2097152, array['image/jpeg', 'image/png'])
on conflict (id) do update set
  public = excluded.public, file_size_limit = excluded.file_size_limit, allowed_mime_types = excluded.allowed_mime_types;

drop policy if exists "household uploads recipe images" on storage.objects;
create policy "household uploads recipe images" on storage.objects for insert to authenticated
  with check (bucket_id = 'recipe-images' and (storage.foldername(name))[1] = public.my_household()::text);

drop policy if exists "household deletes recipe images" on storage.objects;
create policy "household deletes recipe images" on storage.objects for delete to authenticated
  using (bucket_id = 'recipe-images' and (storage.foldername(name))[1] = public.my_household()::text);

-- Check: built-in recipes still without an image_url (should return no rows).
select name as recipe_without_image from recipes where household_id is null and image_url is null order by name;
