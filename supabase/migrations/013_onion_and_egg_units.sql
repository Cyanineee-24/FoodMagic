-- 013_onion_and_egg_units.sql
-- 1) Red onion: one piece is 100 g everywhere. 010 gave it 150 g in ingredient_units, while its display unit
--    (004_seed.sql) was already 100 g; this makes both 100 g. White onion stays 150 g.
-- 2) Eggs are bought by the dozen (12) and the tray (30). Eggs are counted in pieces, so the factors are pieces.
--    Salted eggs are sold the same way.
--
-- Run after 012. Safe to run more than once.

update ingredients
set display_unit = 'pc', grams_per_display_unit = 100
where name = 'Red onion';

insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select id, 'piece', 100 from ingredients where name = 'Red onion'
on conflict (ingredient_id, unit_name) do update set to_base_factor = excluded.to_base_factor;

insert into ingredient_units (ingredient_id, unit_name, to_base_factor)
select i.id, u.unit_name, u.factor
from ingredients i
cross join (values ('dozen', 12), ('tray', 30)) as u(unit_name, factor)
where i.name in ('Eggs', 'Salted egg') and i.base_unit = 'pc'
on conflict (ingredient_id, unit_name) do update set to_base_factor = excluded.to_base_factor;

-- Check: should list Red onion piece 100, and dozen 12 / tray 30 for both egg rows.
select i.name, u.unit_name, u.to_base_factor
from ingredient_units u join ingredients i on i.id = u.ingredient_id
where i.name in ('Red onion', 'Eggs', 'Salted egg')
order by i.name, u.to_base_factor;
