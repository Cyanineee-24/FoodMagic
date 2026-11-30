-- 005_update_prices.sql
-- Food Magic: replace estimated seed prices with published prices (prepared 2026-11-30).
-- Sources:
--   DTI_SRP   = DTI Basic Necessities and Prime Commodities SRP bulletin effective 11 May 2026
--               (latest bulletin found; DTI says no price increases until 31 Dec 2026).
--   DA_MARKET = DA Bantay Presyo monitoring. Pork belly, kasim and whole chicken are Metro Manila
--               averages for 22 Nov 2026 (as reported by Daily Tribune). Everything else is from
--               DA Bantay Presyo data 16 Oct to 5 Nov 2026 as summarised by FarmyHub: Metro Manila
--               where a figure was given, otherwise the national average (see the CSV 'area' column).
-- Full list with sources: docs/food-magic-prices-2026-11.csv
--
-- Safe to run more than once. Matches ingredients by name (case-insensitive) against several
-- aliases per price. It does NOT create ingredients. At the end it lists what did not match,
-- so you can add the exact names from 004_seed.sql to the aliases and run it again.
--
-- per_quantity is worked out from each ingredient's base_unit:
--   g / ml -> grams or ml in the priced pack (1 kg = 1000, a 155 g can = 155)
--   pc     -> pieces in the pack if known (1 can, 1 egg); else uses grams_per_display_unit;
--             otherwise the row is skipped and listed at the end.
--   Fruit and vegetables that 004_seed.sql counts in pieces (eggplant, corn, calamansi, saba,
--   mango, lakatan) are priced per kg by DA. piece_sizes below converts them to a per-piece price
--   using a typical weight, e.g. eggplant ₱78.64/kg x 100 g = ₱7.86 per piece.
--
-- Water is not priced: it is a pantry staple and never goes on a shopping list.

begin;

create temp table new_prices (
  aliases text[], item text, price_php numeric(10,2),
  qty_base numeric, pieces numeric, per_label text, source price_source, as_of date
) on commit drop;

insert into new_prices values
  (array['canned sardines','sardines','sardines in tomato sauce','canned sardines in tomato sauce','sardinas'], 'Canned sardines in tomato sauce', 20.50, 155, 1, '155 g can', 'DTI_SRP', date '2026-05-11'),
  (array['condensed milk','sweetened condensed milk','condensada','condensed creamer'], 'Sweetened condensed creamer', 44.50, 390, 1, '390 g can', 'DTI_SRP', date '2026-05-11'),
  (array['evaporated milk','evap','filled milk','evaporated filled milk'], 'Evaporated filled milk', 48.00, 370, 1, '370 ml can', 'DTI_SRP', date '2026-05-11'),
  (array['powdered milk','milk powder'], 'Powdered milk', 50.00, 135, 1, '135 g pack', 'DTI_SRP', date '2026-05-11'),
  (array['coffee','3-in-1 coffee','instant coffee','coffee 3-in-1'], 'Coffee 3-in-1 original', 7.75, 20, 1, '20 g sachet', 'DTI_SRP', date '2026-05-11'),
  (array['pandesal','pan de sal'], 'Pandesal', 27.25, 250, 10, '250 g pack of 10', 'DTI_SRP', date '2026-05-11'),
  (array['loaf bread','tasty bread','white bread','bread','sliced bread'], 'Loaf bread', 44.00, 450, 1, '450 g loaf', 'DTI_SRP', date '2026-05-11'),
  (array['instant noodles','instant mami','mami noodles','instant mami noodles'], 'Instant mami noodles', 9.00, 55, 1, '55 g pack', 'DTI_SRP', date '2026-05-11'),
  (array['salt','iodized salt','table salt'], 'Iodized salt', 31.50, 1000, null, '1 kg pack', 'DTI_SRP', date '2026-05-11'),
  (array['rock salt','coarse salt','rock salt (iodized)'], 'Iodized rock salt', 25.00, 1000, null, '1 kg pack', 'DTI_SRP', date '2026-05-11'),
  (array['luncheon meat','spam','chinese style luncheon meat'], 'Luncheon meat', 40.00, 165, 1, '165 g can', 'DTI_SRP', date '2026-05-11'),
  (array['meat loaf','meatloaf'], 'Meat loaf', 21.75, 150, 1, '150 g can', 'DTI_SRP', date '2026-05-11'),
  (array['corned beef'], 'Corned beef', 36.75, 150, 1, '150 g can', 'DTI_SRP', date '2026-05-11'),
  (array['beef loaf'], 'Beef loaf', 18.15, 150, 1, '150 g can', 'DTI_SRP', date '2026-05-11'),
  (array['vinegar','white vinegar','cane vinegar','suka'], 'Vinegar', 19.25, 350, 1, '350 ml bottle', 'DTI_SRP', date '2026-05-11'),
  (array['fish sauce','patis','fish sauce (patis)'], 'Fish sauce (patis)', 28.50, 350, 1, '350 ml bottle', 'DTI_SRP', date '2026-05-11'),
  (array['soy sauce','toyo'], 'Soy sauce', 21.25, 350, 1, '350 ml bottle', 'DTI_SRP', date '2026-05-11'),
  (array['pork belly','liempo','pork liempo','pork belly (liempo)'], 'Pork belly (liempo)', 368.86, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-22'),
  (array['pork kasim','kasim','pork shoulder','pork ham','pork ham (kasim)','pork','pork (kasim)','pork pigue','pigue','pork shoulder (kasim)'], 'Pork ham (kasim)', 310.38, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-22'),
  (array['chicken','whole chicken','chicken whole','dressed chicken','chicken (whole)','chicken, cut up'], 'Whole chicken', 199.92, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-22'),
  (array['rice','regular rice','regular milled rice'], 'Rice, local regular milled', 46.29, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['well-milled rice','well milled rice'], 'Rice, local well milled', 50.79, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['premium rice'], 'Rice, local premium', 54.86, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['special rice','jasmine rice','dinorado'], 'Rice, local special', 59.43, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['mung beans','monggo','munggo','mungbean','mung bean','mung beans (monggo)'], 'Mung beans (monggo)', 146.67, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['bangus','milkfish','milkfish (bangus)'], 'Bangus (milkfish)', 244.83, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['galunggong','round scad','galunggong (round scad)','round scad (galunggong)'], 'Galunggong, local', 301.30, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['tilapia'], 'Tilapia', 172.29, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['alumahan','mackerel','indian mackerel'], 'Alumahan', 355.00, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['squid','pusit'], 'Squid (pusit)', 262.63, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['tamban','fresh sardines'], 'Tamban (fresh sardines)', 116.71, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['tambakol','yellowfin tuna','tuna','fresh tuna'], 'Yellowfin tuna (tambakol)', 284.80, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['beef brisket','beef','brisket','beef (brisket)'], 'Beef brisket', 444.71, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['beef rump','beef sirloin','lean beef','tapadera'], 'Beef rump (lean)', 502.89, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['egg','eggs','chicken egg','chicken eggs'], 'Chicken egg, white', 8.32, 58, 1, '1 piece', 'DA_MARKET', date '2026-11-05'),
  (array['banana lakatan','lakatan','banana (lakatan)'], 'Banana, lakatan', 83.28, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['banana','banana latundan','latundan'], 'Banana, latundan', 83.93, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['saba','saba banana','banana saba','plantain'], 'Banana, saba', 45.73, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['calamansi','kalamansi'], 'Calamansi', 107.78, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['mango','ripe mango','carabao mango','mango (ripe)'], 'Mango, carabao', 263.00, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['papaya','ripe papaya'], 'Papaya', 64.85, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['watermelon','pakwan'], 'Watermelon', 77.33, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['melon','cantaloupe'], 'Melon', 94.48, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['avocado'], 'Avocado', 120.01, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['pomelo','suha'], 'Pomelo', 199.17, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['bell pepper','green bell pepper','bell pepper (green)'], 'Bell pepper, green', 286.41, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['red bell pepper','bell pepper (red)'], 'Bell pepper, red', 259.95, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['broccoli'], 'Broccoli', 244.97, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['cabbage','repolyo'], 'Cabbage', 175.63, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['carrot','carrots'], 'Carrots', 121.67, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['cauliflower'], 'Cauliflower', 229.11, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['celery','kintsay'], 'Celery', 295.17, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['sayote','chayote','sayote (chayote)'], 'Sayote (chayote)', 50.06, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['baguio beans','green beans','habichuelas','string beans (baguio)'], 'Baguio beans', 126.47, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['lettuce','romaine lettuce','lettuce romaine'], 'Lettuce, romaine', 172.22, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['pechay baguio','bok choy','napa cabbage','wombok','chinese cabbage'], 'Pechay Baguio', 103.42, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['potato','potatoes','white potato'], 'White potato', 146.06, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['ampalaya','bitter gourd','bitter melon','ampalaya (bitter gourd)'], 'Ampalaya', 98.38, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['eggplant','talong'], 'Eggplant', 78.64, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['pechay','pechay native','native pechay','pechay (bok choy)'], 'Pechay, native', 96.39, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['sitaw','string beans','yardlong beans','long beans','sitao','sitaw (string beans)'], 'Sitaw (string beans)', 125.28, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['squash','kalabasa','squash (kalabasa)','kalabasa (squash)'], 'Squash (kalabasa)', 46.80, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['tomato','tomatoes','kamatis'], 'Tomato', 90.76, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['chili','siling labuyo','red chili','bird''s eye chili','chili pepper','labuyo','siling labuyo (bird''s eye chili)'], 'Chili, red', 334.41, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['garlic','bawang','imported garlic'], 'Garlic, imported', 148.38, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['native garlic'], 'Garlic, native', 174.92, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['ginger','luya'], 'Ginger', 193.13, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['onion','red onion','sibuyas','onions'], 'Red onion, local', 132.20, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['white onion'], 'White onion, local', 137.45, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['coconut oil'], 'Coconut oil', 159.98, 1000, 1, '1 L bottle', 'DA_MARKET', date '2026-11-05'),
  (array['cooking oil','vegetable oil','palm oil','oil'], 'Palm oil (cooking oil)', 108.46, 1000, 1, '1 L bottle', 'DA_MARKET', date '2026-11-05'),
  (array['brown sugar','muscovado'], 'Sugar, brown', 68.22, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['white sugar','refined sugar','sugar'], 'Sugar, refined', 80.73, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['washed sugar'], 'Sugar, washed', 75.08, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['sweet corn','corn','corn on the cob','yellow corn'], 'Sweet corn, on the cob', 83.89, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05'),
  (array['glutinous corn','white corn'], 'White glutinous corn, on the cob', 140.00, 1000, null, '1 kg', 'DA_MARKET', date '2026-11-05');

-- Typical sizes for produce that DA prices per kg but 004_seed.sql counts in pieces.
-- The per-piece price is the per-kg price scaled by the weight of pc_count pieces.
create temp table piece_sizes (
  item text primary key, pc_count numeric, pc_grams numeric, pc_label text
) on commit drop;

insert into piece_sizes values
  ('Eggplant',               1,  100, '1 pc (about 100 g)'),
  ('Sweet corn, on the cob', 1,  250, '1 ear (about 250 g)'),
  ('Calamansi',              15, 250, '15 pc (about 250 g)'),
  ('Banana, saba',           6, 1000, '6 pc (about 1 kg)'),
  ('Mango, carabao',         1,  285, '1 pc (about 285 g, 3-4 per kg)'),
  ('Banana, lakatan',        1,  110, '1 pc (about 110 g, 8-10 per kg)');

create temp table matched on commit drop as
select distinct on (i.id)
  i.id as ingredient_id, i.name, n.item,
  case when i.base_unit = 'pc' and n.pieces is null and s.item is not null
       then round(n.price_php * s.pc_grams / n.qty_base, 2) else n.price_php end as price_php,
  case when i.base_unit = 'pc' and n.pieces is null and s.item is not null
       then s.pc_label else n.per_label end as per_label,
  n.source, n.as_of,
  case
    when i.base_unit in ('g','ml') then n.qty_base
    when n.pieces is not null then n.pieces
    when s.item is not null then s.pc_count
    when i.grams_per_display_unit > 0 then round(n.qty_base / i.grams_per_display_unit, 2)
  end as per_quantity
from ingredients i
join new_prices n on lower(trim(i.name)) = any(n.aliases)
left join piece_sizes s on s.item = n.item
order by i.id, array_position(n.aliases, lower(trim(i.name)));   -- prefer the closest alias

insert into prices (ingredient_id, price_php, per_quantity, per_label, source, as_of)
select ingredient_id, price_php, per_quantity, per_label, source, as_of
from matched where per_quantity is not null
on conflict (ingredient_id) do update set
  price_php    = excluded.price_php,
  per_quantity = excluded.per_quantity,
  per_label    = excluded.per_label,
  source       = excluded.source,
  as_of        = excluded.as_of;

-- 1) What was updated
select name as ingredient, item as matched_price, price_php, per_label, source, as_of, per_quantity
from matched order by name;

-- 2) Matched but skipped (piece-based ingredient with no size in piece_sizes)
select name as skipped_ingredient, item, per_label from matched where per_quantity is null;

-- 3) Ingredients still on the old estimated price (no published price found, or name did not match)
select i.name as still_estimated, i.category, p.price_php, p.as_of
from ingredients i left join prices p on p.ingredient_id = i.id
where i.id not in (select ingredient_id from matched where per_quantity is not null)
order by i.category, i.name;

commit;
