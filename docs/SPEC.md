# Food Magic: spec

Decided with the student on 2026-11-30. The core idea never changes: **the fridge is the base, and Grocery and Cook read from it.**

## Accounts and households
- Supabase Auth, email + password. Register asks for name, email, password, and either **create a household** (gets an invite code like `FM-7K2Q`) or **join with an invite code**.
- One fridge per household. A user belongs to exactly one household. Members can leave from the Household page.
- Forgot password: request a reset email, then set a new password from the link (Supabase recovery flow).
- Household page: household name, invite code with Copy, member list, **My dislikes**, link to **Household prices**, Log out.

## Fridge (mockups: Fridge, EditIngredient, Cart)
- Table of the household's ingredients: name, category, amount (base unit), last updated, edit button.
- Add ingredient from a **searchable ingredient list** (our `ingredients` table, which includes names mapped to Spoonacular). Never free text, so names always match recipes.
- Edit: change amount (+/- buttons), mark as **pantry staple**, or remove.
- **Pantry staples** (salt, pepper, oil, water, sugar, soy sauce, vinegar by default) are assumed at home: left off shopping lists and not deducted when cooking.
- No expiry dates.
- **Cart check-in**: when shopping is done, the ticket appears as a cart. For each item the user enters the amount actually bought and marks Bought or Not bought. Bought amounts are added to the fridge. Not-bought items stay for next time. When every item is handled, the ticket is archived. Nothing is ever added to the fridge automatically.

## Grocery (mockups: GroceryPlan, GroceryList, GroceryTickets, TicketDetail, Prices)
Plan page, in order:
1. Budget (PHP).
2. Food type, multi-select: Breakfast, Lunch, Dinner, Snack, Dessert, Drink.
3. How many people.
4. Leave out: pre-filled from the user's saved dislikes; changes apply to this list only.
5. Pick dishes (several). Each dish card shows source (Our recipes / Spoonacular), how many items to buy, and the **estimated cost of the missing items**. Dishes that cost more than the budget left are flagged.

Shopping list:
- Merge the same ingredient across dishes (300 g + 200 g chicken = 500 g), scale by people, subtract what the fridge has, skip staples.
- Each line: include checkbox, item, amount to buy, price source badge (DTI SRP / DA market / Your price), price.
- Total against budget with a progress bar. Over budget: red warning, saving is still allowed.
- Name and save as a **grocery ticket** (status: active → in cart → archived).

Tickets page: Active tickets (cards) and Archived (table). Archived ticket detail shows planned vs bought per item, total spent, and **Reuse this list** (starts a new plan with the same dishes, recalculated from today's fridge).

Prices:
- Default prices are seeded by hand from **DTI SRP** bulletins (packaged goods) and **DA** market price monitoring (fresh food), each with `source` and `as_of`.
- Any household member can set their own price; it applies to their household only and shows who set it. Reset returns to the default.

## Cook (mockups: Cook, Recipe, CookConfirm, AddRecipe)
- Filters: food type, people, dislikes (pre-filled). 
- Results from **our recipes + Spoonacular together**, ranked: "Cook now: you have everything" first, then "Missing 1 to 2 ingredients".
- Show a line when recipes were hidden because of dislikes, e.g. "2 recipes hidden because of your dislikes. Show them".
- Recipe page: photo, name, tagline, prep / cook / serves / difficulty, ingredients scaled to the people count with a check for what's in the fridge, staples listed separately, numbered method.
- **Cook this** opens a confirm dialog listing what will be deducted and what is left. Confirm deducts from the fridge and writes `cook_log`.
- **Add your own recipe**: name, tagline, food type, serves, prep, cook, difficulty, ingredient rows (picked from the ingredient list, amount, base unit), method steps, photo upload (Supabase Storage). Saved to the household.

## Recipes
- **Filipino cuisine is required.** Spoonacular has few, so our own `recipes` table is seeded with common Filipino dishes: adobo, sinigang, tinola, nilaga, pancit canton, sisig, champorado, turon, kare-kare, arroz caldo, tortang talong, ginisang monggo, adobong sitaw, and more. `household_id` null means built-in.
- Spoonacular: use complexSearch with `type` (meal type), `excludeIngredients` (dislikes), and findByIngredients for Cook. Cache results in `recipes_cache`; the free plan has a daily limit. If Spoonacular fails, show our recipes only with a notice.
- Scale by servings: a recipe for 4 cooked for 6 uses 1.5 × every amount.

## Units
Every ingredient has one base unit: g, ml or pc. Convert recipe units (cups, tbsp, lbs, Spoonacular's metric amounts) into the base unit in `UnitService`. Display friendly units ("1 head", "1 bundle") only as labels.

## States every page needs
Empty fridge, no dish fits, no tickets, no search results, over budget, could not save (retry), Spoonacular unavailable, wrong invite code / login error under the field, loading skeletons.
