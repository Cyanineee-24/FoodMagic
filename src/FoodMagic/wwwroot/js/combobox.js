// Keyboard support for Components/Shared/SearchCombobox.razor. Plain JavaScript, no framework.
// Blazor handles the keys; this only stops the browser's own action for them while the list is open
// (Enter submitting a form, arrows moving the cursor, Escape clearing a search box).
export function init(input) {
  if (!input || input.dataset.combobox) return;
  input.dataset.combobox = "1";
  input.addEventListener("keydown", (e) => {
    const open = input.getAttribute("aria-expanded") === "true";
    if (e.key === "ArrowDown" || e.key === "ArrowUp") e.preventDefault();
    else if ((e.key === "Enter" || e.key === "Escape") && open) e.preventDefault();
  });
}

// Keeps the highlighted option visible when the list scrolls.
export function reveal(id) {
  const el = document.getElementById(id);
  if (el) el.scrollIntoView({ block: "nearest" });
}
