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
