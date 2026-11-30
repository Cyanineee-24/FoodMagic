-- Food Magic: initial schema. Run in the Supabase SQL editor (or with the Supabase CLI).
-- Amounts are in each ingredient's base unit (g, ml or pc). Money is PHP.

create extension if not exists pgcrypto;

-- Households and profiles ---------------------------------------------------
create table households (
  id uuid primary key default gen_random_uuid(),
  name text not null,
  invite_code text not null unique,
  created_at timestamptz not null default now()
);

create table profiles (
  id uuid primary key references auth.users(id) on delete cascade,
  household_id uuid references households(id) on delete set null,
  name text not null,
  created_at timestamptz not null default now()
);

-- Ingredients (shared master list) -------------------------------------------
create type base_unit as enum ('g', 'ml', 'pc');

create table ingredients (
  id bigint generated always as identity primary key,
  name text not null unique,
  category text not null default 'Other',          -- Produce, Meat and fish, Dairy and eggs, Pantry, ...
  base_unit base_unit not null,
  spoonacular_id int unique,
  is_staple boolean not null default false,        -- default staple flag
  display_unit text,                               -- optional label, e.g. 'head', 'bundle'
  grams_per_display_unit numeric                   -- e.g. 1 head garlic = 40 g
);

create table user_dislikes (
  user_id uuid not null references profiles(id) on delete cascade,
  ingredient_id bigint not null references ingredients(id) on delete cascade,
  primary key (user_id, ingredient_id)
);

-- Fridge ----------------------------------------------------------------------
create table fridge_items (
  household_id uuid not null references households(id) on delete cascade,
  ingredient_id bigint not null references ingredients(id),
  quantity numeric not null default 0 check (quantity >= 0),
  is_staple boolean,                               -- null = use ingredients.is_staple
  updated_by uuid references profiles(id),
  updated_at timestamptz not null default now(),
  primary key (household_id, ingredient_id)
);

-- Prices ----------------------------------------------------------------------
create type price_source as enum ('DTI_SRP', 'DA_MARKET');

create table prices (
  ingredient_id bigint primary key references ingredients(id) on delete cascade,
  price_php numeric(10,2) not null,
  per_quantity numeric not null,                   -- in base unit, e.g. 1000 for per kg
  per_label text not null,                         -- e.g. '1 kg', '155 g can'
  source price_source not null,
  as_of date not null
);

create table household_prices (
  household_id uuid not null references households(id) on delete cascade,
  ingredient_id bigint not null references ingredients(id) on delete cascade,
  price_php numeric(10,2) not null,
  per_quantity numeric not null,
  updated_by uuid references profiles(id),
  updated_at timestamptz not null default now(),
  primary key (household_id, ingredient_id)
);

-- Recipes -----------------------------------------------------------------------
create type meal_type as enum ('breakfast', 'lunch', 'dinner', 'snack', 'dessert', 'drink');
create type recipe_source as enum ('own', 'spoonacular');

create table recipes (
  id bigint generated always as identity primary key,
  household_id uuid references households(id) on delete cascade,  -- null = built-in Filipino recipe
  name text not null,
  tagline text,
  meal_types meal_type[] not null,
  servings int not null check (servings > 0),
  prep_minutes int,
  cook_minutes int,
  difficulty text check (difficulty in ('Easy', 'Medium', 'Hard')),
  method text[] not null default '{}',             -- numbered steps
  photo_path text,                                 -- Supabase Storage path
  created_by uuid references profiles(id),
  created_at timestamptz not null default now()
);

create table recipe_ingredients (
  recipe_id bigint not null references recipes(id) on delete cascade,
  ingredient_id bigint not null references ingredients(id),
  quantity numeric not null check (quantity > 0),  -- base unit, for recipes.servings
  primary key (recipe_id, ingredient_id)
);

create table recipes_cache (
  spoonacular_id int primary key,
  data jsonb not null,
  fetched_at timestamptz not null default now()
);

-- Grocery tickets -------------------------------------------------------------
create type ticket_status as enum ('active', 'in_cart', 'archived');
create type item_status as enum ('pending', 'bought', 'not_bought');

create table grocery_tickets (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references households(id) on delete cascade,
  name text not null,
  budget numeric(10,2) not null,
  people int not null,
  status ticket_status not null default 'active',
  created_by uuid references profiles(id),
  created_at timestamptz not null default now(),
  checked_in_by uuid references profiles(id),
  archived_at timestamptz
);

create table grocery_ticket_dishes (
  id bigint generated always as identity primary key,
  ticket_id uuid not null references grocery_tickets(id) on delete cascade,
  source recipe_source not null,
  recipe_id bigint,                                -- when source = 'own'
  spoonacular_id int,                              -- when source = 'spoonacular'
  name text not null,
  meal_type meal_type,
  people int not null
);

create table grocery_ticket_items (
  id bigint generated always as identity primary key,
  ticket_id uuid not null references grocery_tickets(id) on delete cascade,
  ingredient_id bigint not null references ingredients(id),
  quantity_needed numeric not null,
  quantity_bought numeric,
  price_php numeric(10,2) not null,
  price_source text not null,                      -- 'DTI_SRP' | 'DA_MARKET' | 'HOUSEHOLD'
  included boolean not null default true,
  status item_status not null default 'pending'
);

create table cook_log (
  id bigint generated always as identity primary key,
  household_id uuid not null references households(id) on delete cascade,
  source recipe_source not null,
  recipe_id bigint,
  spoonacular_id int,
  people int not null,
  cooked_by uuid references profiles(id),
  cooked_at timestamptz not null default now()
);

-- Helper: the caller's household ----------------------------------------------
create or replace function my_household() returns uuid
language sql stable security definer set search_path = public as $$
  select household_id from profiles where id = auth.uid()
$$;

-- Row Level Security ----------------------------------------------------------
alter table households enable row level security;
alter table profiles enable row level security;
alter table ingredients enable row level security;
alter table user_dislikes enable row level security;
alter table fridge_items enable row level security;
alter table prices enable row level security;
alter table household_prices enable row level security;
alter table recipes enable row level security;
alter table recipe_ingredients enable row level security;
alter table recipes_cache enable row level security;
alter table grocery_tickets enable row level security;
alter table grocery_ticket_dishes enable row level security;
alter table grocery_ticket_items enable row level security;
alter table cook_log enable row level security;

-- Shared read-only reference data
create policy "read ingredients" on ingredients for select to authenticated using (true);
create policy "read prices" on prices for select to authenticated using (true);
create policy "read cache" on recipes_cache for select to authenticated using (true);
-- recipes_cache is written by the server with the service role key (bypasses RLS).

-- Households: members see their own. Creating/joining goes through the functions below.
create policy "see my household" on households for select to authenticated using (id = my_household());
create policy "rename my household" on households for update to authenticated using (id = my_household());

create policy "see household members" on profiles for select to authenticated
  using (id = auth.uid() or household_id = my_household());
create policy "insert own profile" on profiles for insert to authenticated with check (id = auth.uid());
create policy "update own profile" on profiles for update to authenticated using (id = auth.uid());

create policy "own dislikes" on user_dislikes for all to authenticated
  using (user_id = auth.uid()) with check (user_id = auth.uid());

-- Household-scoped tables
create policy "household fridge" on fridge_items for all to authenticated
  using (household_id = my_household()) with check (household_id = my_household());
create policy "household prices" on household_prices for all to authenticated
  using (household_id = my_household()) with check (household_id = my_household());
create policy "household tickets" on grocery_tickets for all to authenticated
  using (household_id = my_household()) with check (household_id = my_household());
create policy "household cook log" on cook_log for all to authenticated
  using (household_id = my_household()) with check (household_id = my_household());

create policy "ticket dishes" on grocery_ticket_dishes for all to authenticated
  using (exists (select 1 from grocery_tickets t where t.id = ticket_id and t.household_id = my_household()))
  with check (exists (select 1 from grocery_tickets t where t.id = ticket_id and t.household_id = my_household()));
create policy "ticket items" on grocery_ticket_items for all to authenticated
  using (exists (select 1 from grocery_tickets t where t.id = ticket_id and t.household_id = my_household()))
  with check (exists (select 1 from grocery_tickets t where t.id = ticket_id and t.household_id = my_household()));

-- Recipes: built-in ones are readable by all; household ones only by that household.
create policy "read recipes" on recipes for select to authenticated
  using (household_id is null or household_id = my_household());
create policy "write household recipes" on recipes for all to authenticated
  using (household_id = my_household()) with check (household_id = my_household());
create policy "read recipe ingredients" on recipe_ingredients for select to authenticated
  using (exists (select 1 from recipes r where r.id = recipe_id and (r.household_id is null or r.household_id = my_household())));
create policy "write recipe ingredients" on recipe_ingredients for all to authenticated
  using (exists (select 1 from recipes r where r.id = recipe_id and r.household_id = my_household()))
  with check (exists (select 1 from recipes r where r.id = recipe_id and r.household_id = my_household()));

-- Create or join a household (called after sign-up) ---------------------------
create or replace function create_household(p_name text, p_user_name text) returns households
language plpgsql security definer set search_path = public as $$
declare h households; code text;
begin
  loop
    code := 'FM-' || upper(substr(encode(gen_random_bytes(4), 'base64'), 1, 4));
    code := translate(code, '+/=0O1I', 'XYZ8Q7L');
    exit when not exists (select 1 from households where invite_code = code);
  end loop;
  insert into households(name, invite_code) values (p_name, code) returning * into h;
  insert into profiles(id, household_id, name) values (auth.uid(), h.id, p_user_name)
    on conflict (id) do update set household_id = h.id, name = excluded.name;
  return h;
end $$;

create or replace function join_household(p_code text, p_user_name text) returns households
language plpgsql security definer set search_path = public as $$
declare h households;
begin
  select * into h from households where invite_code = upper(trim(p_code));
  if h.id is null then raise exception 'INVALID_INVITE_CODE'; end if;
  insert into profiles(id, household_id, name) values (auth.uid(), h.id, p_user_name)
    on conflict (id) do update set household_id = h.id, name = excluded.name;
  return h;
end $$;

-- Preview a code before joining (shows name and member count only)
create or replace function preview_household(p_code text) returns table(name text, members bigint)
language sql security definer set search_path = public as $$
  select h.name, count(p.id) from households h left join profiles p on p.household_id = h.id
  where h.invite_code = upper(trim(p_code)) group by h.name
$$;

grant execute on function create_household(text, text), join_household(text, text), preview_household(text) to authenticated;
