// The Content-Security-Policy forbids inline scripts, so behaviour is wired here.
document.querySelectorAll("[data-print]").forEach((button) => button.addEventListener("click", () => window.print()));
