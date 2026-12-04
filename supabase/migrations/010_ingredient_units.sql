-- 010_ingredient_units.sql
-- Extra units people can type amounts in (kg, L, head, clove, piece, cup...), per ingredient.
-- Amounts are still stored in the ingredient's base unit (g, ml or pc): the app multiplies
-- what was typed by to_base_factor before saving. The base unit itself is always allowed and is
-- not listed here. Cooking deduction is unchanged (it never reads this table).
--
-- Safe to run more than once.

create table if not exists ingredient_units (
  ingredient_id bigint not null references ingredients(id) on delete cascade,
  unit_name text not null check (length(trim(unit_name)) > 0),
  to_base_factor numeric not null check (to_base_factor > 0),
  primary key (ingredient_id, unit_name)
);

alter table ingredient_units enable row level security;

-- Shared reference data, like ingredients: everyone signed in can read it, nobody writes it from the app.
drop policy if exists "read ingredient units" on ingredient_units;
create policy "read ingredient units" on ingredient_units for select to authenticated using (true);

-- 1) Every gram-based ingredient can be entered in kg, every ml-based one in L.
insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select id, 'kg', 1000 from ingredients where base_unit = 'g'
on conflict (ingredient_id, unit_name) do nothing;

insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select id, 'L', 1000 from ingredients where base_unit = 'ml'
on conflict (ingredient_id, unit_name) do nothing;

-- 2) Liquids are measured with spoons and cups (water is never tracked, so it is left out).
insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select i.id, u.unit_name, u.factor
from ingredients i
cross join (values ('tsp', 5), ('tbsp', 15), ('cup', 240)) as u(unit_name, factor)
where i.base_unit = 'ml' and lower(i.name) <> 'water'
on conflict (ingredient_id, unit_name) do nothing;

-- 3) The friendly unit 004_seed.sql already gives an ingredient (pack, can, head, bundle, loaf...)
--    can also be typed. 'pc' on a gram-based ingredient becomes 'piece'.
insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select id, case when display_unit = 'pc' then 'piece' else display_unit end, grams_per_display_unit
from ingredients
where display_unit is not null and grams_per_display_unit > 0 and base_unit <> 'pc'
on conflict (ingredient_id, unit_name) do nothing;

-- 4) Kitchen and market units for our Filipino ingredients. These win over step 3.
--    Weights are typical, for converting only; the fridge always keeps the exact grams.
insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select i.id, v.unit_name, v.factor
from (values
  -- Produce
  ('Garlic',                     'head',   40),
  ('Garlic',                     'clove',  5),
  ('Red onion',                  'piece',  150),
  ('White onion',                'piece',  150),
  ('Tomato',                     'piece',  120),
  ('Ginger',                     'thumb',  25),
  ('Cucumber',                   'piece',  300),
  ('Ampalaya (bitter gourd)',    'piece',  250),
  ('Kamote (sweet potato)',      'piece',  200),
  ('Labanos (radish)',           'piece',  300),
  ('Okra',                       'piece',  15),
  ('Lettuce',                    'head',   300),
  ('Celery',                     'stalk',  40),
  ('Spring onion',               'stalk',  10),
  ('Lemongrass (tanglad)',       'stalk',  25),
  -- Meat and fish
  ('Whole chicken',              'piece',  1200),
  ('Chicken thigh',              'piece',  150),
  ('Chicken breast',             'piece',  250),
  ('Chicken wings',              'piece',  90),
  ('Pork chop',                  'piece',  180),
  ('Milkfish (bangus)',          'piece',  500),
  ('Tilapia',                    'piece',  250),
  ('Round scad (galunggong)',    'piece',  100),
  ('Dried herring (tuyo)',       'piece',  15),
  ('Hotdog',                     'piece',  50),
  ('Longganisa',                 'piece',  45),
  ('Bacon',                      'slice',  20),
  -- Dairy
  ('Butter',                     'bar',    225),
  ('Butter',                     'tbsp',   14),
  ('Margarine',                  'tbsp',   14),
  ('Coconut milk',               'can',    400),
  -- Pantry (dry goods by the cup and spoon, rice by the sack)
  ('Rice',                       'cup',    185),
  ('Rice',                       'sack',   25000),
  ('Glutinous rice (malagkit)',  'cup',    200),
  ('All-purpose flour',          'cup',    125),
  ('All-purpose flour',          'tbsp',   8),
  ('Rice flour',                 'cup',    160),
  ('Cornstarch',                 'tbsp',   8),
  ('Sugar',                      'cup',    200),
  ('Sugar',                      'tbsp',   12.5),
  ('Sugar',                      'tsp',    4),
  ('Brown sugar',                'cup',    220),
  ('Brown sugar',                'tbsp',   14),
  ('Salt',                       'tsp',    6),
  ('Salt',                       'tbsp',   18),
  ('Black pepper',               'tsp',    2.5),
  ('Baking powder',              'tsp',    4),
  ('Cocoa powder',               'tbsp',   5),
  ('Mung beans (monggo)',        'cup',    200),
  ('Peanuts',                    'cup',    145),
  ('Green peas',                 'cup',    145),
  ('Banana ketchup',             'tbsp',   17),
  ('Mayonnaise',                 'tbsp',   14),
  ('Peanut butter',              'tbsp',   16),
  ('Shrimp paste (bagoong alamang)', 'tbsp', 18),
  ('Tomato paste',               'tbsp',   16),
  ('Loaf bread',                 'slice',  30)
) as v(name, unit_name, factor)
join ingredients i on i.name = v.name
on conflict (ingredient_id, unit_name) do update set to_base_factor = excluded.to_base_factor;
