-- Food Magic: cart check-in. Run in the Supabase SQL editor after 008. Safe to run more than once.
-- Both functions run as the caller, so Row Level Security keeps them inside the caller's household.

-- "Done shopping": the ticket moves from active to in_cart. Does nothing if it's already in the cart.
create or replace function start_check_in(p_ticket_id uuid) returns ticket_status
language plpgsql security invoker set search_path = public as $$
declare s ticket_status;
begin
  update grocery_tickets set status = 'in_cart'
   where id = p_ticket_id and household_id = my_household() and status = 'active';
  select status into s from grocery_tickets where id = p_ticket_id and household_id = my_household();
  if s is null then raise exception 'TICKET_NOT_FOUND'; end if;
  return s;
end $$;

-- Check in items, all in one transaction:
--   bought      -> record the amount and add it to the fridge (fridge_add)
--   not_bought  -> record it; it stays on the ticket as not bought
-- Only items still pending are changed, so pressing the button twice (or two people at once) never adds
-- to the fridge twice. When no included item is pending any more, the ticket is archived.
-- p_items: [{"item_id": 12, "status": "bought" | "not_bought", "quantity_bought": 750}]
-- Returns the ticket's status afterwards ('in_cart' or 'archived').
create or replace function check_in_items(p_ticket_id uuid, p_items jsonb) returns ticket_status
language plpgsql security invoker set search_path = public as $$
declare t grocery_tickets; x jsonb; it grocery_ticket_items; amount numeric; remaining int;
begin
  select * into t from grocery_tickets where id = p_ticket_id and household_id = my_household() for update;
  if t.id is null then raise exception 'TICKET_NOT_FOUND'; end if;
  if t.status = 'archived' then raise exception 'TICKET_ARCHIVED'; end if;

  for x in select * from jsonb_array_elements(coalesce(p_items, '[]'::jsonb)) loop
    select * into it from grocery_ticket_items
     where id = (x->>'item_id')::bigint and ticket_id = t.id for update;
    if it.id is null or not it.included or it.status <> 'pending' then continue; end if;

    if x->>'status' = 'bought' then
      amount := nullif(x->>'quantity_bought', '')::numeric;
      if amount is null or amount <= 0 then raise exception 'AMOUNT_MUST_BE_POSITIVE'; end if;
      update grocery_ticket_items set status = 'bought', quantity_bought = amount where id = it.id;
      perform fridge_add(it.ingredient_id, amount);
    elsif x->>'status' = 'not_bought' then
      update grocery_ticket_items set status = 'not_bought', quantity_bought = null where id = it.id;
    end if;
  end loop;

  select count(*) into remaining from grocery_ticket_items
   where ticket_id = t.id and included and status = 'pending';

  if remaining = 0 then
    update grocery_tickets set status = 'archived', archived_at = now(), checked_in_by = auth.uid() where id = t.id;
    return 'archived';
  end if;

  update grocery_tickets set status = 'in_cart' where id = t.id and status = 'active';
  return 'in_cart';
end $$;

revoke execute on function start_check_in(uuid) from public, anon;
revoke execute on function check_in_items(uuid, jsonb) from public, anon;
grant execute on function start_check_in(uuid) to authenticated;
grant execute on function check_in_items(uuid, jsonb) to authenticated;
