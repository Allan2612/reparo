// Page behaviour. The Content-Security-Policy forbids inline scripts, so everything is wired here, with
// delegated listeners on document: htmx (hx-boost) swaps the page body, and these keep working after a swap.
(() => {
  const $ = (selector, root = document) => root.querySelector(selector);

  function setMenu(open) {
    const sidebar = $(".sidebar");
    if (!sidebar) return;
    const next = open ?? !sidebar.classList.contains("open");
    sidebar.classList.toggle("open", next);
    $(".scrim")?.classList.toggle("open", next);
    $("[data-menu]")?.setAttribute("aria-expanded", String(next));
  }

  // Theme buttons show the saved choice (theme.js keeps the choice; the buttons come and go with htmx swaps).
  function syncThemeButtons() {
    const choice = window.reparoTheme?.get() ?? "system";
    document.querySelectorAll("[data-theme-set]").forEach((button) =>
      button.setAttribute("aria-pressed", String(button.getAttribute("data-theme-set") === choice)));
  }

  // <details class="menu"> closes when clicking anywhere else, like a dropdown.
  function closeMenus(except) {
    document.querySelectorAll("details.menu[open]").forEach((menu) => { if (menu !== except) menu.open = false; });
  }

  document.addEventListener("click", (event) => {
    const target = event.target;
    if (!(target instanceof Element)) return;
    closeMenus(target.closest("details.menu"));

    const themeButton = target.closest("[data-theme-set]");
    if (themeButton) {
      window.reparoTheme?.set(themeButton.getAttribute("data-theme-set"));
      syncThemeButtons();
      themeButton.closest("details.menu")?.removeAttribute("open");
      return;
    }

    if (target.closest("[data-menu]")) { setMenu(); return; }
    if (target.closest(".scrim")) { setMenu(false); return; }
    if (target.closest("[data-print]")) { window.print(); return; }

    const opener = target.closest("[data-open]");
    if (opener) {
      const dialog = document.getElementById(opener.getAttribute("data-open"));
      if (dialog instanceof HTMLDialogElement) {
        dialog.showModal();
        dialog.querySelector("textarea, input:not([type=hidden]), select")?.focus();
      }
      return;
    }

    const closer = target.closest("[data-close]");
    if (closer) closer.closest("dialog")?.close();
  });

  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape") { setMenu(false); closeMenus(null); }
    const typing = /^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement?.tagName ?? "");
    if (event.key === "/" && !typing) {
      const search = $("#global-search");
      if (search) { event.preventDefault(); search.focus(); }
    }
  });

  // hx-confirm questions open the page's own dialog instead of the browser's confirm().
  document.addEventListener("htmx:confirm", (event) => {
    const question = event.detail.question;
    if (!question) return;
    event.preventDefault();
    const dialog = $("#confirm-dialog");
    $("#confirm-text", dialog).textContent = question;
    dialog.returnValue = "";
    dialog.addEventListener("close", () => {
      if (dialog.returnValue === "ok") event.detail.issueRequest(true);
    }, { once: true });
    dialog.showModal();
  });

  // Thin progress bar while a boosted page or form is loading.
  document.addEventListener("htmx:beforeRequest", () => document.body.classList.add("loading"));
  document.addEventListener("htmx:afterRequest", () => document.body.classList.remove("loading"));
  document.addEventListener("htmx:afterSwap", () => { setMenu(false); syncThemeButtons(); });
  syncThemeButtons(); // the script is deferred: the page is parsed by now
})();
