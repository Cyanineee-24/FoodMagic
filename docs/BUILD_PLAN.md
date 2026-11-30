# Build plan

Build one phase at a time. Each phase ends with: `dotnet build` passes, tests pass, the pages match their mockups, and a git commit.
Paste the prompt in quotes into Claude Code to start a phase.

## Phase 0: Project setup
"Read CLAUDE.md and docs/SPEC.md. Create the .NET 10 Blazor Web App (Interactive Server) in src/FoodMagic and an xUnit project in tests/FoodMagic.Tests, with a solution file. Add the Supabase NuGet package, a .gitignore that excludes appsettings.Development.json, and appsettings.Development.example.json with placeholder keys. Set up wwwroot/app.css with the design tokens, Google Fonts, and copy mockups/assets into wwwroot/images. Build MainLayout and AuthLayout to match the header and split layout in the mockups."

Before Phase 1, create a free Supabase project, run `supabase/migrations/001_init.sql` and then `002_fix_create_household.sql` in its SQL editor, and put the URL and anon key in `appsettings.Development.json`.

## Phase 1: Accounts and households
Mockups: Login, Register, ForgotPassword, JoinHousehold, Household.
"Build Phase 1 from docs/BUILD_PLAN.md: email sign-up and log in with Supabase Auth, create or join a household using the create_household / join_household / preview_household SQL functions, forgot and reset password, the Household page with invite code, members, my dislikes and log out. Protect every app page so logged-out users go to Login."

## Phase 2: Seed data
"Write supabase/migrations/003_seed.sql: about 150 common ingredients in the Philippines with category, base unit and staple flag; default prices from DTI SRP and DA market prices with source and as_of; and at least 25 Filipino recipes (adobo, sinigang na baboy, tinola, nilaga, pancit canton, sisig, champorado, turon, kare-kare, arroz caldo, tortang talong, ginisang monggo, adobong sitaw, lumpia, menudo, caldereta, bulalo, laing, ginataang kalabasa, bistek, lugaw, halo-halo, buko juice, sago't gulaman, puto) with servings, meal types, ingredients in base units and method steps. Mark prices as sample values to check against the latest DTI and DA bulletins."

## Phase 3: Fridge
Mockups: Fridge, EditIngredient, EmptyStates.
"Build Phase 3: the Fridge page with search and category filter, add ingredient from the searchable list, edit amount / staple / remove, and the empty, error and loading states."

## Phase 4: Recipes and Cook
Mockups: Cook, Recipe, CookConfirm, AddRecipe.
"Build Phase 4: RecipeService that searches our recipes and Spoonacular together (server-side key, cache in recipes_cache, fall back to our recipes if Spoonacular fails), UnitService to convert into base units, scaling by people, dislike filtering with the 'N recipes hidden' line, ranking by cook now / missing 1 to 2, the Recipe page, Cook this with the confirm dialog that deducts from the fridge and writes cook_log, and Add your own recipe with photo upload to Supabase Storage. Unit test scaling, conversion and the missing-ingredient math."

## Phase 5: Grocery
Mockups: GroceryPlan, GroceryList, GroceryTickets, TicketDetail, Prices.
"Build Phase 5: the plan page (budget, food types, people, dislikes, dish picks with estimated missing cost), GroceryService that merges ingredients across dishes, subtracts the fridge, skips staples and prices each line (household price, else default), the shopping list with budget bar and over-budget warning, saving tickets, the Tickets page, archived ticket detail with Reuse this list, and the Household prices page. Unit test merging and pricing."

## Phase 6: Cart check-in
Mockups: Cart, Dashboard.
"Build Phase 6: Done shopping moves a ticket to in_cart; the Cart page records amount bought and bought / not bought per item, adds bought amounts to the fridge, and archives the ticket when every item is handled. Then build the Dashboard: greeting, cart banner, the three action cards with the brand icons, 'You can cook these tonight', and the active ticket."

## Phase 7: Polish
"Go through every page against its mockup at 1440px and 375px wide. Fix layout, copy, focus states, aria labels, empty / error / loading states, and contrast. Run all tests."
