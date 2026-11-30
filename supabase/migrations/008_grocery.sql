-- Food Magic: grocery tickets and household prices. Run in the Supabase SQL editor after 007.
-- Safe to run more than once. Both functions run as the caller, so Row Level Security keeps them
-- inside the caller's household.

-- Save a grocery ticket with its dishes and items, all or nothing. Returns the new ticket id.
-- p_ticket:  {"name", "budget", "people"}
-- p_dishes:  [{"source": "own"|"spoonacular", "recipe_id", "spoonacular_id", "name", "meal_type", "people"}]
-- p_items:   [{"ingredient_id", "quantity_needed", "price_php", "price_source", "included"}]
create or replace function create_grocery_ticket(p_ticket jsonb, p_dishes jsonb, p_items jsonb) returns uuid
language plpgsql security invoker set search_path = public as $$
declare h uuid := my_household(); tid uuid;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if coalesce(trim(p_ticket->>'name'), '') = '' then raise exception 'NAME_REQUIRED'; end if;
  if jsonb_array_length(coalesce(p_items, '[]'::jsonb)) = 0 then raise exception 'ITEMS_REQUIRED'; end if;

  insert into grocery_tickets (household_id, name, budget, people, status, created_by)
  values (h, trim(p_ticket->>'name'), (p_ticket->>'budget')::numeric, (p_ticket->>'people')::int, 'active', auth.uid())
  returning id into tid;

  insert into grocery_ticket_dishes (ticket_id, source, recipe_id, spoonacular_id, name, meal_type, people)
  select tid, (d->>'source')::recipe_source, nullif(d->>'recipe_id', '')::bigint, nullif(d->>'spoonacular_id', '')::int,
         d->>'name', nullif(d->>'meal_type', '')::meal_type, (d->>'people')::int
  from jsonb_array_elements(coalesce(p_dishes, '[]'::jsonb)) d;

  insert into grocery_ticket_items (ticket_id, ingredient_id, quantity_needed, price_php, price_source, included)
  select tid, (i->>'ingredient_id')::bigint, (i->>'quantity_needed')::numeric, (i->>'price_php')::numeric,
         i->>'price_source', coalesce((i->>'included')::boolean, true)
  from jsonb_array_elements(p_items) i;

  return tid;
end $$;

-- Set the household's own price for an ingredient (per_quantity is in the ingredient's base unit).
create or replace function set_household_price(p_ingredient_id bigint, p_price numeric, p_per_quantity numeric)
returns household_prices
language plpgsql security invoker set search_path = public as $$
declare h uuid := my_household(); r household_prices;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if p_price is null or p_price < 0 then raise exception 'PRICE_MUST_NOT_BE_NEGATIVE'; end if;
  if p_per_quantity is null or p_per_quantity <= 0 then raise exception 'PER_QUANTITY_MUST_BE_POSITIVE'; end if;

  insert into household_prices (household_id, ingredient_id, price_php, per_quantity, updated_by, updated_at)
  values (h, p_ingredient_id, p_price, p_per_quantity, auth.uid(), now())
  on conflict (household_id, ingredient_id) do update set
    price_php = excluded.price_php, per_quantity = excluded.per_quantity,
    updated_by = excluded.updated_by, updated_at = excluded.updated_at
  returning * into r;
  return r;
end $$;

revoke execute on function create_grocery_ticket(jsonb, jsonb, jsonb) from public, anon;
revoke execute on function set_household_price(bigint, numeric, numeric) from public, anon;
grant execute on function create_grocery_ticket(jsonb, jsonb, jsonb) to authenticated;
grant execute on function set_household_price(bigint, numeric, numeric) to authenticated;
