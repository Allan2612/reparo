// Theme: "system" (default), "light" or "dark", saved in localStorage. Loaded in <head> without defer, so the
// theme is set before the first paint (no white flash). Sets data-theme for our CSS and data-bs-theme for
// Bootstrap's own components (select arrows, dropdowns). Printing always uses the light theme.
(() => {
  const KEY = "reparo.theme";
  const root = document.documentElement;
  const media = window.matchMedia("(prefers-color-scheme: dark)");

  const stored = () => {
    try { return localStorage.getItem(KEY) || "system"; } catch { return "system"; }
  };

  function apply(choice = stored()) {
    const theme = choice === "system" ? (media.matches ? "dark" : "light") : choice;
    root.dataset.theme = theme;
    root.dataset.themeChoice = choice;
    root.setAttribute("data-bs-theme", theme);
  }

  window.reparoTheme = {
    get: stored,
    set(choice) {
      try { localStorage.setItem(KEY, choice); } catch { /* private mode: still apply for this page */ }
      apply(choice);
    },
  };

  media.addEventListener("change", () => apply());
  window.addEventListener("beforeprint", () => apply("light"));
  window.addEventListener("afterprint", () => apply());
  apply();
})();
