-- 014_household_ingredients.sql
-- 1) Household-only ingredients: a household can add an ingredient the list doesn't have (e.g. "Pasta sauce").
--    ingredients.household_id: null = built-in (everyone sees it), set = only that household sees it.
-- 2) create_household_ingredient(): adds one, with an optional household price.
-- 3) More built-in ingredients that Spoonacular recipes often need, with units and prices.
--    Prices are DTI-SRP-style estimates per pack for packaged goods and DA-style per kg for fresh food.
-- 4) "Spaghetti" becomes "Spaghetti (pasta)", so searching or matching "pasta" finds it.
--
-- Run after 013. Safe to run more than once.

-- 1) Household-only ingredients ------------------------------------------------------------------------
alter table ingredients add column if not exists household_id uuid references households(id) on delete cascade;

-- Names were unique across the whole table. Now: unique among built-ins, and unique within each household.
-- (create_household_ingredient also refuses a name that a built-in already has.)
alter table ingredients drop constraint if exists ingredients_name_key;
create unique index if not exists ingredients_builtin_name_key on ingredients (lower(name)) where household_id is null;
create unique index if not exists ingredients_household_name_key on ingredients (household_id, lower(name)) where household_id is not null;
create index if not exists ingredients_household_idx on ingredients (household_id) where household_id is not null;

-- Everyone signed in sees built-ins; a household sees its own as well. Inserts only for your own household.
drop policy if exists "read ingredients" on ingredients;
create policy "read ingredients" on ingredients for select to authenticated
  using (household_id is null or household_id = my_household());

drop policy if exists "household adds ingredients" on ingredients;
create policy "household adds ingredients" on ingredients for insert to authenticated
  with check (household_id is not null and household_id = my_household());

-- 2) Adding one -----------------------------------------------------------------------------------------
-- p_price is optional: when given, it is saved as the household's price for p_per_quantity base units
-- (e.g. ₱85 per 1000 g). Returns the new ingredient's id.
create or replace function create_household_ingredient(
  p_name text, p_category text, p_base_unit base_unit, p_price numeric default null, p_per_quantity numeric default null
) returns bigint
language plpgsql security invoker set search_path = public as $$
declare
  h uuid := my_household();
  n text := btrim(regexp_replace(coalesce(p_name, ''), '\s+', ' ', 'g'));
  iid bigint;
begin
  if h is null then raise exception 'NO_HOUSEHOLD'; end if;
  if length(n) < 2 or length(n) > 60 then raise exception 'INGREDIENT_NAME_LENGTH'; end if;
  if p_category is null or p_category not in ('Meat and fish', 'Produce', 'Pantry', 'Dairy and eggs') then
    raise exception 'INGREDIENT_BAD_CATEGORY';
  end if;
  if p_price is not null and (p_price < 0 or p_price > 1000000 or p_per_quantity is null or p_per_quantity <= 0) then
    raise exception 'INGREDIENT_BAD_PRICE';
  end if;
  if exists (select 1 from ingredients where lower(name) = lower(n) and (household_id is null or household_id = h)) then
    raise exception 'INGREDIENT_EXISTS';
  end if;

  insert into ingredients (name, category, base_unit, is_staple, household_id)
  values (n, p_category, p_base_unit, false, h)
  returning id into iid;

  if p_price is not null then
    insert into household_prices (household_id, ingredient_id, price_php, per_quantity, updated_by, updated_at)
    values (h, iid, round(p_price, 2), p_per_quantity, auth.uid(), now());
  end if;

  return iid;
end $$;

revoke execute on function create_household_ingredient(text, text, base_unit, numeric, numeric) from public, anon;
grant execute on function create_household_ingredient(text, text, base_unit, numeric, numeric) to authenticated;

-- 3) Pasta is spaghetti -------------------------------------------------------------------------------
update ingredients set name = 'Spaghetti (pasta)' where name = 'Spaghetti' and household_id is null;

-- 4) More built-in ingredients --------------------------------------------------------------------------
-- Already in the list (no change): butter, cheese, fresh milk, all-purpose cream, loaf bread, hotdog,
-- corned beef, canned sardines, canned tuna, mayonnaise, banana ketchup.
insert into ingredients (name, category, base_unit, is_staple, display_unit, grams_per_display_unit)
values
  ('Elbow macaroni',      'Pantry',         'g',  false, 'pack',   400),
  ('Tomato ketchup',      'Pantry',         'g',  false, 'bottle', 320),
  ('Ham',                 'Meat and fish',  'g',  false, 'pack',   250),
  ('Bread crumbs',        'Pantry',         'g',  false, 'pack',   230),
  ('Olive oil',           'Pantry',         'ml', false, 'bottle', 250),
  ('Honey',               'Pantry',         'g',  false, 'bottle', 250),
  ('Rolled oats',         'Pantry',         'g',  false, 'pack',   400),
  ('Baking soda',         'Pantry',         'g',  false, 'pack',   100),
  ('Paprika',             'Pantry',         'g',  false, 'pack',   30),
  ('Ground cinnamon',     'Pantry',         'g',  false, 'pack',   30),
  ('Garlic powder',       'Pantry',         'g',  false, 'pack',   30),
  ('Ground cumin',        'Pantry',         'g',  false, 'pack',   30),
  ('Chili powder',        'Pantry',         'g',  false, 'pack',   30),
  ('Dried oregano',       'Pantry',         'g',  false, 'pack',   10),
  ('Dried basil',         'Pantry',         'g',  false, 'pack',   10),
  ('Cream cheese',        'Dairy and eggs', 'g',  false, 'bar',    225),
  ('Mozzarella cheese',   'Dairy and eggs', 'g',  false, 'pack',   200),
  ('Parmesan cheese',     'Dairy and eggs', 'g',  false, 'pack',   80),
  ('Plain yogurt',        'Dairy and eggs', 'g',  false, 'pack',   100),
  ('Broccoli',            'Produce',        'g',  false, 'head',   300),
  ('Spinach',             'Produce',        'g',  false, 'bundle', 250),
  ('Apple',               'Produce',        'pc', false, null,     null)
on conflict ((lower(name))) where household_id is null do nothing;

-- Prices: packaged goods per pack (whole packs, like DTI SRP items); fresh food per kg or per piece.
insert into prices (ingredient_id, price_php, per_quantity, per_label, source, as_of)
select i.id, v.price, v.per_quantity, v.per_label, v.source::price_source, date '2026-12-01'
from (values
  ('Elbow macaroni',     62::numeric,  400::numeric, '400 g pack',   'DTI_SRP'),
  ('Tomato ketchup',     45,           320,          '320 g bottle', 'DTI_SRP'),
  ('Ham',                120,          250,          '250 g pack',   'DTI_SRP'),
  ('Bread crumbs',       55,           230,          '230 g pack',   'DTI_SRP'),
  ('Olive oil',          260,          250,          '250 ml bottle','DTI_SRP'),
  ('Honey',              180,          250,          '250 g bottle', 'DTI_SRP'),
  ('Rolled oats',        95,           400,          '400 g pack',   'DTI_SRP'),
  ('Baking soda',        25,           100,          '100 g pack',   'DTI_SRP'),
  ('Paprika',            45,           30,           '30 g pack',    'DTI_SRP'),
  ('Ground cinnamon',    45,           30,           '30 g pack',    'DTI_SRP'),
  ('Garlic powder',      40,           30,           '30 g pack',    'DTI_SRP'),
  ('Ground cumin',       45,           30,           '30 g pack',    'DTI_SRP'),
  ('Chili powder',       40,           30,           '30 g pack',    'DTI_SRP'),
  ('Dried oregano',      35,           10,           '10 g pack',    'DTI_SRP'),
  ('Dried basil',        35,           10,           '10 g pack',    'DTI_SRP'),
  ('Cream cheese',       135,          225,          '225 g bar',    'DTI_SRP'),
  ('Mozzarella cheese',  190,          200,          '200 g pack',   'DTI_SRP'),
  ('Parmesan cheese',    230,          80,           '80 g pack',    'DTI_SRP'),
  ('Plain yogurt',       40,           100,          '100 g pack',   'DTI_SRP'),
  ('Broccoli',           180,          1000,         '1 kg',         'DA_MARKET'),
  ('Spinach',            160,          1000,         '1 kg',         'DA_MARKET'),
  ('Apple',              25,           1,            '1 pc',         'DA_MARKET')
) as v(name, price, per_quantity, per_label, source)
join ingredients i on i.name = v.name and i.household_id is null
on conflict (ingredient_id) do nothing;

-- Units: kg / L like every other ingredient, the pack size, and kitchen measures where recipes use them.
insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select id, case base_unit when 'g' then 'kg' else 'L' end, 1000
from ingredients
where household_id is null and base_unit in ('g', 'ml')
  and name in ('Elbow macaroni', 'Tomato ketchup', 'Ham', 'Bread crumbs', 'Olive oil', 'Honey', 'Rolled oats',
               'Baking soda', 'Paprika', 'Ground cinnamon', 'Garlic powder', 'Ground cumin', 'Chili powder',
               'Dried oregano', 'Dried basil', 'Cream cheese', 'Mozzarella cheese', 'Parmesan cheese',
               'Plain yogurt', 'Broccoli', 'Spinach')
on conflict (ingredient_id, unit_name) do nothing;

insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select i.id, v.unit_name, v.factor
from (values
  ('Elbow macaroni',    'pack',   400), ('Elbow macaroni', 'cup', 105),
  ('Tomato ketchup',    'bottle', 320), ('Tomato ketchup', 'tbsp', 17),
  ('Ham',               'pack',   250), ('Ham', 'slice', 25),
  ('Bread crumbs',      'pack',   230), ('Bread crumbs', 'cup', 110),
  ('Olive oil',         'bottle', 250), ('Olive oil', 'tsp', 5), ('Olive oil', 'tbsp', 15), ('Olive oil', 'cup', 240),
  ('Honey',             'bottle', 250), ('Honey', 'tbsp', 21), ('Honey', 'tsp', 7),
  ('Rolled oats',       'pack',   400), ('Rolled oats', 'cup', 90),
  ('Baking soda',       'pack',   100), ('Baking soda', 'tsp', 5),
  ('Paprika',           'pack',   30),  ('Paprika', 'tsp', 2.5),
  ('Ground cinnamon',   'pack',   30),  ('Ground cinnamon', 'tsp', 2.5),
  ('Garlic powder',     'pack',   30),  ('Garlic powder', 'tsp', 3),
  ('Ground cumin',      'pack',   30),  ('Ground cumin', 'tsp', 2.5),
  ('Chili powder',      'pack',   30),  ('Chili powder', 'tsp', 2.5),
  ('Dried oregano',     'pack',   10),  ('Dried oregano', 'tsp', 1),
  ('Dried basil',       'pack',   10),  ('Dried basil', 'tsp', 1),
  ('Cream cheese',      'bar',    225), ('Cream cheese', 'tbsp', 15),
  ('Mozzarella cheese', 'pack',   200), ('Mozzarella cheese', 'cup', 110),
  ('Parmesan cheese',   'pack',   80),  ('Parmesan cheese', 'tbsp', 5),
  ('Plain yogurt',      'pack',   100), ('Plain yogurt', 'cup', 245),
  ('Broccoli',          'head',   300),
  ('Spinach',           'bundle', 250),
  ('Apple',             'dozen',  12)
) as v(name, unit_name, factor)
join ingredients i on i.name = v.name and i.household_id is null
on conflict (ingredient_id, unit_name) do nothing;

-- Check: the 22 new built-ins and Spaghetti (pasta) with their price labels (should be 23 rows, none without a price).
select i.name, i.base_unit, p.per_label, p.price_php
from ingredients i left join prices p on p.ingredient_id = i.id
where i.household_id is null and i.name in (
  'Spaghetti (pasta)', 'Elbow macaroni', 'Tomato ketchup', 'Ham', 'Bread crumbs', 'Olive oil', 'Honey', 'Rolled oats',
  'Baking soda', 'Paprika', 'Ground cinnamon', 'Garlic powder', 'Ground cumin', 'Chili powder', 'Dried oregano',
  'Dried basil', 'Cream cheese', 'Mozzarella cheese', 'Parmesan cheese', 'Plain yogurt', 'Broccoli', 'Spinach', 'Apple')
order by i.name;
