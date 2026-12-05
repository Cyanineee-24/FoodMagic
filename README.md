# Food Magic

A shared "virtual fridge" for one household. Everyone in the household records what ingredients they have, then:

- **Cook** shows the Filipino dishes (and online recipes) they can make right now from the fridge, and takes the used amounts out when they cook.
- **Grocery** builds a priced shopping list of only what's missing for the dishes they pick, within a budget, and turns it into a ticket they check in after shopping.

Built as a student project (CSIT321-style course) for the client Venz Virni T. Blanza.

---

## Contents

1. [Features](#features)
2. [Tech stack](#tech-stack)
3. [Getting started](#getting-started)
4. [Configuration](#configuration)
5. [Database migrations](#database-migrations)
6. [Pages](#pages)
7. [How it works](#how-it-works)
8. [Images](#images)
9. [Design](#design)
10. [Accessibility and responsive layout](#accessibility-and-responsive-layout)
11. [Project structure](#project-structure)
12. [Testing](#testing)
13. [Working on the project](#working-on-the-project)
14. [Data sources and credits](#data-sources-and-credits)

---

## Features

### Accounts and households
- Sign up and log in with email and password (Supabase Auth). Forgot password and reset password by email.
- When registering, either **create a household** or **join one** with an invite code. After registering you're sent to Login with an "Account created" banner and your email filled in.
- An invite link (`/join?code=FM-7K2Q9P`) keeps the code through Register or Login, so the new member lands in the right household.
- Invite codes look like `FM-7K2Q9P` (6 letters/digits). The Household page shows the code, the members, and lets you leave.
- **Dislikes**: each member keeps their own list. The Household page also shows everyone's dislikes (read only), and Cook and Grocery can leave out either **the whole household's** dislikes or **just mine**.
- All data (fridge, tickets, prices, own recipes, photos) belongs to the household and is shared by its members.

### Fridge
- Search the ingredient list (173 built-in ingredients, Filipino and English names and common synonyms, e.g. "Sitaw (string beans)") and add an amount. Search boxes work with the keyboard (↑/↓, Enter, Escape) and have a clear (×) button.
- Not on the list? **Add a household ingredient** (name, category, unit, optional price). Only your household sees it.
- **Unit dropdown**: enter amounts in any unit the ingredient allows (g, kg, head, clove, piece, cup, dozen, tray...). The amount is converted and stored in the ingredient's base unit.
- Amounts are shown in a friendly way: `1 kg`, `3 heads`, `130 g (about 3 heads)`, `18 pc (1½ dozen)`.
- Edit an item (amount with −/+ steps in the chosen unit, staple setting), or remove it with the trash button: a confirm, then an **Undo** toast for a few seconds.
- **Pantry staples** (salt, oil, soy sauce...) are assumed at home: never put on shopping lists and never deducted when cooking.
- Filter by category, search the fridge, see who updated it last.

### Cook
- Pick a food type (breakfast, lunch, dinner, snack, dessert, drink) and the number of people.
- Results are grouped: **can cook now**, **missing 1 to 2 ingredients**, and other matches. Each card has the dish photo, source, facts, and what's missing.
- **Leave out** ingredients (the household's dislikes, or just yours); recipes using them are hidden, with a "Show them" option.
- Recipes come from our 28 built-in Filipino recipes, the household's own recipes, and the **Spoonacular** library.
- **Add a recipe** (primary button above the results): name, tagline, food type, servings, times, difficulty, ingredients with units, numbered method steps, and an optional photo (JPG or PNG, up to 2 MB).
- Recipe page: photo, facts, servings scaling (kept in the address, so a reload keeps it), ingredient check against the fridge, **Cook this** (deducts the used amounts, then a "Cooked …!" dialog lists what came out of the fridge) and **Add missing to grocery**.
- **Delete recipe** on recipes your household added (never built-in or Spoonacular ones), with a confirm dialog. It also deletes the recipe's photo from storage.

### Grocery
- **Plan**: set a budget, food types and people, leave out dislikes, then pick dishes. Each dish card shows its photo and the estimated cost of what's missing.
- **Shopping list**: ingredients merged across dishes, minus what's in the fridge, staples skipped, each line priced. A budget bar warns when you go over. Untick lines you don't need, name the list and save it as a ticket. The pencil next to a price edits the household price right there (price + "per" unit, Enter saves, Escape cancels); the line and total update at once.
- **Tickets**: active tickets (shopping / in cart) and archived ones, with small dish photos.
- **Ticket detail**: dishes (with photos), what was planned and bought, budget, planned and spent amounts. **Reuse this list** starts a new plan with the same dishes.
- **Household prices**: every ingredient's default price and source (DTI SRP or DA market). Set your own price **per any unit** (1 kg, 500 g, 250 g, 1 head, 1 dozen...). Your price wins for your household; Reset goes back to the default. Single prices can also be edited inline on the shopping list and on an active ticket.

### Cart check-in
- After shopping, mark each item **Bought** (with the actual amount, in any unit) or **Not bought**.
- Bought amounts are added to the fridge. Items not bought stay on the ticket. When every item is handled, the ticket is archived.
- "Mark everything bought as planned" for the common case.

### Dashboard
- Greeting in Filipino by time of day ("Magandang umaga"), the three main actions, a reminder when a cart is waiting, dishes you can cook tonight, and the active ticket.

---

## Tech stack

| Part | Choice |
|---|---|
| App | C# on **.NET 10**, **Blazor Web App** with **Interactive Server** render mode (prerendering off). Login, register, join and password pages are static server-rendered. |
| Database | **Supabase** Postgres with **Row Level Security** on every table. Writes go through `security invoker` SQL functions. |
| Auth | Supabase Auth (email + password). The session is kept in an encrypted, http-only cookie and refreshed on the server. |
| Storage | Supabase Storage, public buckets `recipe-images` (current) and `recipe-photos` (older uploads). |
| Recipes | **Spoonacular API**, called only from the server, results cached. |
| Client library | `Supabase` NuGet package (supabase-csharp) 8.x. |
| Styling | Plain CSS: one `wwwroot/app.css` with CSS variables plus scoped `.razor.css` files. No Bootstrap, no JavaScript frameworks (one small plain-JS helper for search dropdowns). |
| Tests | xUnit (`tests/FoodMagic.Tests`). |

---

## Getting started

### 1. Install
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- VS Code (with C# Dev Kit), Visual Studio, or Rider

### 2. Set up Supabase
1. Create a free project at [supabase.com](https://supabase.com).
2. Open the **SQL editor** and run every file in `supabase/migrations/` **in number order** (001, 002, ... 015). Each one is safe to run more than once. See [Database migrations](#database-migrations).
3. Copy the project URL, the anon (publishable) key and the secret (service) key.

### 3. Get a Spoonacular key
Sign up at [spoonacular.com/food-api](https://spoonacular.com/food-api). The free plan allows 50 points a day; the app caches results to stay well under that.

### 4. Configure
Copy `src/FoodMagic/appsettings.Development.example.json` to `src/FoodMagic/appsettings.Development.json` and fill in the keys (see [Configuration](#configuration)). That file is git-ignored.

### 5. Run
```bash
dotnet run --project src/FoodMagic
```
Open the address it prints, register, and create a household.

### 6. Run the tests
```bash
dotnet test
```

---

## Configuration

Keys live in `src/FoodMagic/appsettings.Development.json` (git-ignored) or in .NET user secrets. **Never commit keys.**

| Key | What it is |
|---|---|
| `Supabase:Url` | Project URL, e.g. `https://abcd.supabase.co` |
| `Supabase:Key` | Anon / publishable key. All user reads and writes use it with the user's session, so Row Level Security applies. |
| `Supabase:ServiceKey` | Secret key (`sb_secret_...`). **Server only.** Used just to write the shared Spoonacular cache (`recipes_cache`). |
| `Spoonacular:ApiKey` | Spoonacular API key, sent in the `x-api-key` header from the server. |

---

## Database migrations

Run in order in the Supabase SQL editor.

| File | What it does |
|---|---|
| `001_init.sql` | Schema: households, profiles, ingredients, fridge items, prices, household prices, recipes, recipe ingredients, Spoonacular cache, grocery tickets / dishes / items, cook log, dislikes. Row Level Security policies. |
| `002_fix_create_household.sql` | Fixes household creation (`extensions.gen_random_bytes`). |
| `003_six_char_invite_codes.sql` | 6-character invite codes `FM-XXXXXX`, with a format check. |
| `004_seed.sql` | 151 ingredients (with base unit, category, staple flag, display unit), sample prices, 28 Filipino recipes with ingredients and method. |
| `005_update_prices.sql` | Published DTI SRP and DA market prices, with name aliases and per-piece conversion. |
| `006_fridge_functions.sql` | `fridge_add` and `fridge_set`, so amounts added at the same time by two people are both counted. |
| `007_cook.sql` | `cook_recipe` (deduct and log in one transaction), `create_household_recipe`, the `recipe-photos` bucket. |
| `008_grocery.sql` | `create_grocery_ticket`, `set_household_price`. |
| `009_cart.sql` | `start_check_in`, `check_in_items` (adds bought amounts to the fridge, archives when done). |
| `010_ingredient_units.sql` | `ingredient_units` table: the units each ingredient can be entered in (kg, L, tsp/tbsp/cup, head, clove, piece, pack, cup of rice, sack...). |
| `011_recipe_images.sql` | `recipes.image_url` (only `/images/recipes/...` or `https://`), photos for the 28 built-in recipes, `image_url` in `create_household_recipe`, the public `recipe-images` bucket (JPG/PNG, 2 MB, household folders). |
| `012_recipe_image_delete.sql` | Lets a household see its own storage folder, which Supabase needs before it will delete a photo. |
| `013_onion_and_egg_units.sql` | Red onion is 100 g per piece everywhere; eggs and salted eggs by the dozen (12) and tray (30). |
| `014_household_ingredients.sql` | Household-only ingredients (`ingredients.household_id`, names unique per household), `create_household_ingredient`, 22 more built-in ingredients with units and prices, "Spaghetti (pasta)". |
| `015_household_dislikes.sql` | Members can read (not change) each other's dislikes, for the Household dislikes card and "Cooking for: whole household". |

---

## Pages

| Route | Page |
|---|---|
| `/login`, `/register`, `/forgot-password`, `/reset-password` | Accounts (split screen with a food photo) |
| `/join` | Join a household with an invite code (`?code=` fills it in) |
| `/household` | Household name, invite code, members, your dislikes, household dislikes, leave |
| `/` | Dashboard |
| `/fridge` | Fridge list, add, edit |
| `/fridge/cart/{ticket}` | Cart check-in |
| `/cook` | Recipe results (`?meal=`, `?people=`, `?q=` search) |
| `/cook/recipe/{key}` | Recipe page. Keys are `own-12` or `sp-715538`. |
| `/cook/add` | Add a recipe |
| `/grocery` | Plan |
| `/grocery/list` | Shopping list (choices are kept in the address, so it can be bookmarked or reused) |
| `/grocery/tickets` | Active and archived tickets |
| `/grocery/tickets/{id}` | Ticket detail |
| `/grocery/prices` | Household prices |
| `/not-found`, `/Error` | Not found and error pages |

---

## How it works

### Amounts and units
- Every amount is stored in the ingredient's **base unit**: grams, millilitres or pieces, as `numeric`.
- `ingredient_units` lists the other units an ingredient can be entered in and how many base units each is: garlic head 40 g, clove 5 g; tomato piece 120 g; red onion piece 100 g; white onion piece 150 g; egg dozen 12, tray 30. Every gram-based ingredient also has kg, every liquid has L, tsp, tbsp and cup.
- The forms (Add to fridge, Edit, Cart check-in) multiply what was typed by the unit's factor before saving. Changing the unit on a pre-filled amount converts it (1,500 g becomes 1.5 kg); a number you typed yourself is kept.
- Display only: whole or half numbers of the ingredient's own unit show as that unit (`3 heads`), large amounts in kg / L when nothing is lost (`1.25 kg`, but `1,234 g`), otherwise the amount plus a rough count (`130 g (about 3 heads)`). Counting stops past 20 (`2 kg`, not `50 heads`).
- If the units table can't be read, the app falls back to kg / L and the ingredient's display unit.

### Cooking
- A recipe is checked against the fridge, scaled to the number of people (pieces round up).
- **Cook this** deducts the scaled amounts in one database transaction and writes the cook log. Amounts never go below 0, and staples are never deducted.
- Afterwards a "Cooked …!" dialog lists what was used (up to five lines, then "and N more") with **View fridge** and **Done**, and the recipe's status line is worked out again from the new fridge.

### Grocery list and prices
- Ingredients are merged across the chosen dishes, scaled, and the fridge is subtracted. Staples are skipped.
- Amounts are rounded to what you can ask for at a market: whole pieces, and grams / ml up to the next 10 (50 above 1 kg).
- Each line is priced with the **household's price** if set, otherwise the **default** (DTI SRP for packaged goods, DA market for fresh food).
  - Packaged (DTI) items are bought in whole packs.
  - Fresh food sold by weight is priced proportionally, rounded up to the peso.
  - A household price set per a different unit follows that unit: per kg is by weight, per head is whole heads.
- Editing a price inline (shopping list or active ticket) saves the household price and reprices that line from the amount actually needed, so a line that was a whole pack can become a loose amount. On a ticket the row's amount, price and source are saved too.
- Money is Philippine pesos, shown as `₱1,240`, stored as `numeric(10,2)`.

### Tickets and check-in
- Saving a list creates a ticket (status **active**). "Done shopping" moves it to **in cart**.
- Check-in records each item as bought (with the amount) or not bought, adds bought amounts to the fridge, and archives the ticket when every item is handled. All of that happens in one transaction, so nothing is added twice.

### Spoonacular
- Searched with `complexSearch` (recipe information and ingredients included).
- Searches are cached in memory for 12 hours; every recipe fetched is stored in `recipes_cache` for 30 days.
- Spoonacular ingredients are matched to our ingredient list (including units written in the name, like "garlic cloves").
- If Spoonacular is unavailable or out of quota, pages show our recipes only, with a notice.
- Ticket pages read Spoonacular photos only from the cache, so they never use quota.

### Sessions and security
- The Supabase session is stored as claims in an encrypted cookie (`fm_auth`) and refreshed on the server when less than 5 minutes are left.
- Every query runs as the signed-in user, so **Row Level Security** keeps data inside the household, not only the C# code.
- The service key is used only on the server, only for the shared recipe cache.
- Uploads go into a folder named after the household id; policies allow uploading to, seeing and deleting from your own household's folder only.
- `image_url` only accepts our image folder or `https://` addresses.

---

## Images

### Files shipped with the app (`src/FoodMagic/wwwroot/images/`)

| Folder | Files |
|---|---|
| `auth/` | `login.jpg`, `register.jpg`, `join.jpg` (about 1200 px wide, under 300 KB each) |
| `recipes/` | One `.jpg` per built-in recipe, named after the recipe in lowercase with dashes |
| (root) | `logo.png`, `icon-fridge.png`, `icon-grocery.png`, `icon-cook.png` |

Recipe photo names:
```
adobong-sitaw.jpg        ginataang-kalabasa-at-sitaw.jpg   pancit-canton.jpg
arroz-caldo.jpg          ginisang-monggo.jpg               pinakbet.jpg
beef-caldereta.jpg       halo-halo.jpg                     pork-menudo.jpg
bistek-tagalog.jpg       kare-kare.jpg                     pork-sisig.jpg
buko-juice.jpg           laing.jpg                         puto.jpg
bulalo.jpg               lugaw.jpg                         sagot-gulaman.jpg
champorado.jpg           lumpiang-shanghai.jpg             sinigang-na-baboy.jpg
chicken-adobo.jpg        nilagang-baka.jpg                 tortang-talong.jpg
chicken-afritada.jpg     paksiw-na-bangus.jpg              turon.jpg
chicken-tinola.jpg
```
"Sago't gulaman" is `sagot-gulaman.jpg` (the apostrophe is dropped). Keep photos as JPEG and under about 300 KB so pages load quickly.

### Fallbacks
- Recipe cards, the recipe page and ticket thumbnails show the photo with `object-fit: cover`. If there is no photo, or it fails to load (Blazor `@onerror`), a warm coloured block shows instead.
- The auth panels check on the server that the photo file exists; if not, the panel keeps its solid colour. A dark gradient at the bottom keeps the headline readable over the photo.

---

## Design

The app follows the client-approved page designs closely: layout, copy, spacing and colours.

| Token | Value | Use |
|---|---|---|
| `--cream` | `#FBF6EC` | Page background |
| `--green` | `#2A4B3A` (hover `#1F3A2C`) | Primary buttons, links, active states |
| `--green-soft` | `#E9F0E1` | Success tint, avatar |
| `--orange` | `#D9661F` | Active nav underline, selected chip border, focus ring |
| `--clay-soft` | `#F8E6D8` (text `#7A3317`) | Warning tint |
| `--turmeric-soft` | `#F5EAD2` (text `#6B4512`) | Info tint |
| `--text` | `#2B1D14` (secondary `#4A3A2E`, muted `#6B5B4E`) | Text |
| `--border` | `#E8DCC8` (inputs `#DCCDB4`, rows `#F1E8D8`) | Cards and lines |
| `--error` | `#8E3B1C` | Error text |

- Fonts: **Fraunces** 600/700 for headings, **Nunito Sans** 400/600/700 for everything else. Base 16px, line height 1.5.
- Cards: white, 1px border, 16px radius. Buttons: 48px tall, 12px radius. Content max width 1200px with 24px side padding.
- Interaction: hover, press and focus states in the palette's colours (e.g. green-tinted Bought, clay-tinted Not bought), card lift on hover, all turned off under `prefers-reduced-motion`.
- Every list page has its empty, error and loading state.

---

## Accessibility and responsive layout

- Every input has a visible label (or an accessible name in tables); icon-only buttons have `aria-label`.
- Tap targets are at least 44px; text contrast is at least 4.5:1; icons are inline SVG, never emoji.
- Dialogs are `role="dialog"` / `alertdialog` with `aria-modal` and close with Escape. Questions start on the safe button (Cancel); the "Cooked" dialog starts on Done and keeps Tab inside it. The Fridge remove and Cook dialogs put focus back on the button that opened them.
- Search dropdowns follow the ARIA combobox pattern (`aria-expanded`, `aria-activedescendant`, listbox options).
- Desktop first, but nothing scrolls sideways at 375px wide. Wide tables scroll inside their card.
- Checked with an automated audit (labels, names, target sizes, contrast, one `h1`, duplicate ids, sideways scroll) on every page at 1440px and 375px.

---

## Project structure

```
FoodMagic.sln
src/FoodMagic/
  Components/
    Layout/        MainLayout (top bar: logo, nav, search, avatar), AuthLayout (photo + form)
    Pages/         one .razor per screen (see Pages above)
    Shared/        AuthPhoto, AuthForm, ConfirmDialog, CookConfirmDialog, CookedDialog, EditIngredientDialog,
                   SearchCombobox, CookingForPicker, RecipeCard, PhotoFill, DishThumb, Chip, PriceTag,
                   InlinePrice, EmptyState, ErrorBanner, LoadingSkeleton, FieldMessage, ...
  Models/          C# records for the tables (Tables, Households, Fridge, Recipes, Grocery, Forms)
  Services/
    Supabase*, CurrentUser, SessionRefresher, AuthService, AuthCookie   sessions and auth
    HouseholdService, InviteCode, Dislikes                              households, dislikes
    IngredientCatalog, NewIngredient, FridgeService, UnitService        ingredients, fridge, units
    RecipeService, RecipeMath, RecipeLook, RecipeCache,
    SpoonacularClient, SpoonacularMapper                                recipes and cooking
    GroceryService, GroceryMath, PriceService, PriceUnits, CartMath     grocery, prices, check-in
    Money, PhTime, FriendlyErrors, ComboboxNav                          pesos, Manila time, messages, search keys
  wwwroot/         app.css, images/, js/combobox.js (tiny helper so arrow keys don't scroll the page)
tests/FoodMagic.Tests/   xUnit tests
supabase/migrations/     001 to 015
```

Business logic lives in Services (mostly pure static classes like `GroceryMath`, `RecipeMath`, `UnitService`, `CartMath`) so it can be unit tested; `.razor` files only load data and show it.

---

## Testing

```bash
dotnet test
```

360 xUnit tests cover:
- units: conversion, friendly display, dropdown options, re-expressing amounts
- recipes: scaling, missing ingredients, deductions, Spoonacular mapping and ingredient matching
- grocery: merging across dishes, fridge subtraction, staples, shopping amounts, pack vs loose pricing, household prices per unit, inline repricing
- ingredients and dislikes: household-only ingredients (name rules, synonyms), household vs "just me" dislikes
- search dropdowns: keyboard navigation (wrapping up and down)
- cooking: what the "Cooked" dialog lists
- cart check-in: validation, amounts in other units, progress
- households and sessions: invite codes, tokens, refresh, safe redirects
- recipe images: allowed URLs, upload types, slugs (checked against migration 011), which storage files a delete may touch
- money and Manila time formatting

Features are also checked in a real browser against the Supabase project, at desktop and phone width, before each commit.

---

## Working on the project

- All build phases, 0 to 7 (setup, accounts, seed data, Fridge, Cook, Grocery, cart check-in, polish), are done; new work builds on them.
- Keep business logic in Services, not in `.razor` files, and add tests for it.
- After a change: `dotnet build` with no new warnings, run the tests, and check the page in the browser at desktop and phone width.
- Database changes go in a **new numbered migration**; never edit one that has already been run.
- Commit messages follow **Conventional Commits** with a scope, e.g. `feat(grocery): …`, `fix(auth): …`, `docs(readme): …`.
- Never commit keys, and never add `Co-Authored-By` or AI attribution lines to commit messages.
- `brand/`, `docs/`, `mockups/` and the AI-assistant notes are kept locally and are not in the repository.

---

## Data sources and credits

- Default prices: DTI Suggested Retail Prices (packaged goods) and DA market price monitoring (fresh food), November 2026. Prices without a published source are estimates for the demo.
- Online recipes and their photos: [Spoonacular API](https://spoonacular.com/food-api).
- Logo and icons were made for this project. Built-in recipe and auth photos supplied by the project owner.
