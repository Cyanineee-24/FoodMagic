# Start here

1. Install the **.NET 10 SDK** (https://dotnet.microsoft.com/download), **VS Code**, and the **Claude Code** extension for VS Code. The C# Dev Kit extension helps too.
2. Unzip this folder somewhere, e.g. `Documents/food-magic`, and open it in VS Code (File > Open Folder).
3. Open Claude Code in VS Code. It reads `CLAUDE.md` automatically, so it already knows the app, the stack and the design.
4. Open `docs/BUILD_PLAN.md` and paste the Phase 0 prompt into Claude Code. When it's done, run `dotnet run --project src/FoodMagic` and open the address it prints.
5. Create a free project at https://supabase.com, open its SQL editor, and run each file in `supabase/migrations/` in number order (001, 002, 003, ...). Copy the project URL and anon key into `src/FoodMagic/appsettings.Development.json`.
6. Get a free Spoonacular key at https://spoonacular.com/food-api and add it to the same file.
7. Continue phase by phase. Open `mockups/*.dc.html` in a browser any time to compare.

Tip: put the folder on GitHub (`git init`, then publish from VS Code's Source Control panel) so your work is backed up.
