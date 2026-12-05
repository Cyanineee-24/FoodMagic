-- 015_household_dislikes.sql
-- Household members can see each other's dislikes (read only), for the "Household dislikes" card and for
-- cooking or shopping for the whole household. Adding, changing and removing stay limited to your own
-- (the "own dislikes" policy from 001_init.sql, unchanged).
--
-- Run after 014. Safe to run more than once.

drop policy if exists "household reads dislikes" on user_dislikes;
create policy "household reads dislikes" on user_dislikes for select to authenticated
  using (
    user_id = auth.uid()
    or exists (select 1 from profiles p where p.id = user_dislikes.user_id and p.household_id = my_household())
  );
