# Food Magic

A web app for one household's shared "virtual fridge". Users record what ingredients they have, then:
- **Grocery** builds a priced shopping list of only what is missing for the dishes they pick, within a budget.
- **Cook** shows recipes they can make now from the fridge, and deducts what they used.

Client: Venz Virni T. Blanza. Built by a student for a CSIT321-style course.

## Stack (fixed, do not change)
- **C# only.** .NET 10, **Blazor Web App with Interactive Server render mode** (not WebAssembly).
- **Supabase** for Postgres, Auth (email + password) and Storage (recipe photos). Use the `Supabase` NuGet package (supabase-csharp) on the server.
- **Spoonacular API** for extra recipes, called only from the server. Cache every fetched recipe in `recipes_cache`.
- No JavaScript frameworks. Plain CSS (a single `wwwroot/app.css` with CSS variables) plus scoped `.razor.css` where useful. No Bootstrap.
- Secrets live in `appsettings.Development.json` (git-ignored) or user secrets: `Supabase:Url`, `Supabase:Key`, `Spoonacular:ApiKey`. Never commit keys.

## Where things are
- `docs/SPEC.md`: every screen, flow and business rule. Read it before building a feature.
- `docs/BUILD_PLAN.md`: the order to build things in. Work one phase at a time.
- `supabase/migrations/001_init.sql`: the database schema. Run it in the Supabase SQL editor.
- `mockups/*.dc.html`: the approved design, one file per page. Open them in a browser. Match them closely: layout, copy, spacing, colors. `mockups/Main.dc.html` is the screen flow map.
- `brand/`: original logo and icons. Web-sized copies are in `mockups/assets/`; copy them to `wwwroot/images/`.

## Suggested project layout
```
src/FoodMagic/
  Components/Layout/      MainLayout (top bar: logo, nav Dashboard/Fridge/Grocery/Cook, search, avatar), AuthLayout (split photo + form)
  Components/Pages/       one .razor per mockup page
  Components/Shared/      Chip, AmountInput, PriceTag, EmptyState, ErrorBanner, LoadingSkeleton, ConfirmDialog
  Models/                 C# records matching the tables
  Services/               SupabaseService, AuthService, FridgeService, RecipeService (merges our recipes + Spoonacular),
                          GroceryService (missing-ingredient math, pricing), CookService (deduction), PriceService, UnitService
  wwwroot/app.css, wwwroot/images/
```

## Design tokens (from the mockups and the client's logo)
| Token | Value | Use |
|---|---|---|
| --cream | #FBF6EC | page background |
| --green | #2A4B3A | primary buttons, links, active states (hover #1F3A2C) |
| --green-soft | #E9F0E1 | success tint, avatar |
| --orange | #D9661F | accent: active nav underline, selected chip border (logo orange #E2712D) |
| --clay-soft | #F8E6D8 | warning tint; text on it #7A3317 |
| --turmeric-soft | #F5EAD2 | info tint; text on it #6B4512 |
| --text | #2B1D14 | body text; secondary #4A3A2E; muted #6B5B4E |
| --border | #E8DCC8 | cards; inputs #DCCDB4; row lines #F1E8D8 |
| --error | #8E3B1C | error text |

Fonts (Google Fonts): **Fraunces** 600/700 for headings, **Nunito Sans** 400/600/700 for everything else. Base 16px, line-height 1.5.
Cards: white, 1px border, 16px radius. Buttons: 48px tall, 12px radius. Content max width 1200px, 24px side padding.

## Rules
- Never add Co-Authored-By or Claude attribution lines to commit messages.
- Accessibility: every input has a visible label, icon-only buttons have `aria-label`, tap targets at least 44px, text contrast at least 4.5:1, no emoji as icons (use inline SVG).
- Responsive: desktop first, but nothing may scroll sideways at 375px wide. Tables sit in a horizontally scrollable card.
- Amounts are stored in the ingredient's base unit (g, ml or pc) as `numeric`. Convert for display only.
- All data is scoped to the user's household. Enforce it with Supabase Row Level Security, not only in C#.
- Money is PHP, shown as `₱1,240`. Store as `numeric(10,2)`.
- Every list page needs its empty, error and loading state (see `mockups/EmptyStates.dc.html`).
- Keep business logic in Services, not in `.razor` files, so it can be unit tested (xUnit project `tests/FoodMagic.Tests`).
- After each phase: `dotnet build` with no warnings you introduced, run the tests, and check the page against its mockup.
