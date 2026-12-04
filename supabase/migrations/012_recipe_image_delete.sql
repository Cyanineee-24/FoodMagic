-- 012_recipe_image_delete.sql
-- Lets "Delete recipe" remove the recipe's photo from Storage.
-- Supabase Storage only deletes files the user can also select through its API, and 007/011 only
-- allowed insert and delete. This adds select, limited to the household's own folder in each bucket.
-- (Viewing photos doesn't need it: both buckets are public, so their public URLs keep working for everyone.)
--
-- Run after 011. Safe to run more than once.

drop policy if exists "household sees recipe images" on storage.objects;
create policy "household sees recipe images" on storage.objects for select to authenticated
  using (bucket_id = 'recipe-images' and (storage.foldername(name))[1] = public.my_household()::text);

drop policy if exists "household sees recipe photos" on storage.objects;
create policy "household sees recipe photos" on storage.objects for select to authenticated
  using (bucket_id = 'recipe-photos' and (storage.foldername(name))[1] = public.my_household()::text);
