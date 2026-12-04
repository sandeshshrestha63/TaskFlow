// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Confirmations and auto-submit without inline on* handlers, so the Content Security Policy can forbid inline script.
// Usage: <form data-confirm="Sure?">, <button data-confirm="Sure?">, <input data-autosubmit>.
document.addEventListener("submit", function (e) {
    if (e.target.matches("form[data-confirm]") && !confirm(e.target.dataset.confirm)) e.preventDefault();
});
document.addEventListener("click", function (e) {
    var el = e.target.closest("a[data-confirm], button[data-confirm]");
    if (el && !confirm(el.dataset.confirm)) e.preventDefault();
});
document.addEventListener("change", function (e) {
    if (e.target.matches("[data-autosubmit]") && e.target.form) e.target.form.submit();
});

// Theme: light, dark or system (follows the device, live). Saved per browser; _ThemeScript applies it on load.
(function () {
    var media = window.matchMedia("(prefers-color-scheme: dark)");
    function apply() {
        var choice = localStorage.getItem("tf-theme") || "system";
        var dark = choice === "dark" || (choice === "system" && media.matches);
        document.documentElement.setAttribute("data-theme", dark ? "dark" : "light");
        document.querySelectorAll("[data-theme-choice]").forEach(function (b) {
            b.setAttribute("aria-pressed", String(b.dataset.themeChoice === choice));
        });
    }
    media.addEventListener("change", apply);
    document.addEventListener("click", function (e) {
        var button = e.target.closest("[data-theme-choice]");
        if (!button) return;
        localStorage.setItem("tf-theme", button.dataset.themeChoice);
        apply();
    });
    document.addEventListener("DOMContentLoaded", apply);
})();
