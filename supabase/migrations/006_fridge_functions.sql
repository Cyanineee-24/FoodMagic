-- Food Magic: fridge changes. Run in the Supabase SQL editor after 005_update_prices.sql.
--
-- Adding to the fridge happens in the database, in one statement, so two people adding rice at the
-- same moment both count (read-then-write from the app could lose one of them). Both functions run
-- as the caller (security invoker), so Row Level Security still limits them to the caller's household.
-- Later phases use fridge_add for cart check-in.

-- Add an amount (in the ingredient's base unit) to the household fridge, creating the row if needed.
-- p_set_staple = true also stores p_is_staple (null = use the ingredient's default staple flag);
-- false leaves the row's staple setting as it is.
create or replace function fridge_add(
  p_ingredient_id bigint, p_amount numeric, p_is_staple boolean default null, p_set_staple boolean default false
) returns fridge_items
language plpgsql security invoker set search_path = public as $$
declare h uuid := my_household(); r fridge_items;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if p_amount is null or p_amount <= 0 then raise exception 'AMOUNT_MUST_BE_POSITIVE'; end if;

  insert into fridge_items (household_id, ingredient_id, quantity, is_staple, updated_by, updated_at)
  values (h, p_ingredient_id, p_amount, p_is_staple, auth.uid(), now())
  on conflict (household_id, ingredient_id) do update set
    quantity   = fridge_items.quantity + excluded.quantity,
    is_staple  = case when p_set_staple then excluded.is_staple else fridge_items.is_staple end,
    updated_by = excluded.updated_by,
    updated_at = excluded.updated_at
  returning * into r;
  return r;
end $$;

-- Set the exact amount and staple setting of something already in the fridge (the Edit dialog).
create or replace function fridge_set(p_ingredient_id bigint, p_quantity numeric, p_is_staple boolean)
returns fridge_items
language plpgsql security invoker set search_path = public as $$
declare r fridge_items;
begin
  if p_quantity is null or p_quantity < 0 then raise exception 'AMOUNT_MUST_NOT_BE_NEGATIVE'; end if;

  update fridge_items set
    quantity = p_quantity, is_staple = p_is_staple, updated_by = auth.uid(), updated_at = now()
  where household_id = my_household() and ingredient_id = p_ingredient_id
  returning * into r;

  if r.ingredient_id is null then raise exception 'NOT_IN_FRIDGE'; end if;
  return r;
end $$;

revoke execute on function fridge_add(bigint, numeric, boolean, boolean) from public, anon;
revoke execute on function fridge_set(bigint, numeric, boolean) from public, anon;
grant execute on function fridge_add(bigint, numeric, boolean, boolean) to authenticated;
grant execute on function fridge_set(bigint, numeric, boolean) to authenticated;
